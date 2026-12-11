using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Orquesta el flujo de actualización que ejecuta la tarea programada (AU-2, AU-7, §4.3 del plan): el servidor aplica
/// la versión aprobada y migra la base; cada terminal instala la misma versión recién cuando la base ya la soporta.
/// </summary>
/// <remarks>
/// Application no tiene log: las fallas esperables no se lanzan, se devuelven como <see cref="ResultadoActualizacionDto"/>
/// y <c>Retail.Cli</c> las escribe. El agente solo decide el orden de los pasos; el disco y la red están detrás de los
/// puertos <see cref="IInstaladorVersiones"/> y <see cref="IFuenteActualizaciones"/>.
/// </remarks>
public class AgenteActualizacion : IAgenteActualizacion
{
    private const string CanalPiloto = "piloto";
    private const int VersionesAConservar = 2;

    private readonly IRepository<RegistroActualizacion> _registros;
    private readonly IUnitOfWork _unitOfWork;
    private readonly LectorManifiesto _lector;
    private readonly IFuenteActualizaciones _fuente;
    private readonly IInstaladorVersiones _instalador;
    private readonly IEsquemaBaseDatos _esquema;
    private readonly ISesionesActivas _sesiones;
    private readonly IEquipoServidor _equipoServidor;
    private readonly PoliticaActualizaciones _politica;
    private readonly TimeProvider _reloj;

    public AgenteActualizacion(
        IRepository<RegistroActualizacion> registros,
        IUnitOfWork unitOfWork,
        LectorManifiesto lector,
        IFuenteActualizaciones fuente,
        IInstaladorVersiones instalador,
        IEsquemaBaseDatos esquema,
        ISesionesActivas sesiones,
        IEquipoServidor equipoServidor,
        PoliticaActualizaciones politica,
        TimeProvider reloj)
    {
        _registros = registros ?? throw new ArgumentNullException(nameof(registros));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _lector = lector ?? throw new ArgumentNullException(nameof(lector));
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _instalador = instalador ?? throw new ArgumentNullException(nameof(instalador));
        _esquema = esquema ?? throw new ArgumentNullException(nameof(esquema));
        _sesiones = sesiones ?? throw new ArgumentNullException(nameof(sesiones));
        _equipoServidor = equipoServidor ?? throw new ArgumentNullException(nameof(equipoServidor));
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public async Task<ResultadoActualizacionDto> EjecutarAsync(CancellationToken cancellationToken = default)
    {
        if (!_politica.Habilitada)
        {
            return new ResultadoActualizacionDto(
                ResultadoActualizacion.NoConfigurada,
                "Las actualizaciones automáticas no están configuradas en esta PC.");
        }

        var activa = _instalador.ObtenerVersionActiva();
        if (activa is null)
        {
            return Fallida(
                "La instalación no tiene el formato de carpetas por versión: ejecute convertir-instalacion.ps1 como administrador.");
        }

        ManifiestoActualizacionDto manifiesto;
        try
        {
            manifiesto = await _lector.LeerAsync(_politica.Canal, cancellationToken);
        }
        catch (ManifiestoInvalidoException ex)
        {
            return Fallida(ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return new ResultadoActualizacionDto(
                ResultadoActualizacion.Postergada,
                $"No se pudo consultar el servidor de actualizaciones ({ex.Message}). Se reintentará en la próxima ejecución.");
        }

        var nueva = VersionProducto.Parse(manifiesto.Version);

        // AU-5 (anti-downgrade): por manifiesto nunca se instala una versión igual o menor a la instalada.
        if (nueva <= activa)
        {
            return new ResultadoActualizacionDto(
                ResultadoActualizacion.SinNovedades,
                $"La versión instalada ({activa}) está al día.",
                activa.ToString());
        }

        var servidor = await _equipoServidor.ObtenerAsync(cancellationToken);

        return servidor.EsEstaPc
            ? await EjecutarEnServidorAsync(manifiesto, activa, nueva, cancellationToken)
            : await EjecutarEnTerminalAsync(manifiesto, activa, nueva, cancellationToken);
    }

    public async Task<ResultadoActualizacionDto> RevertirAsync(CancellationToken cancellationToken = default)
    {
        var activa = _instalador.ObtenerVersionActiva();
        if (activa is null)
        {
            return Fallida(
                "La instalación no tiene el formato de carpetas por versión: ejecute convertir-instalacion.ps1 como administrador.");
        }

        var anterior = _instalador.ObtenerVersionAnterior();
        if (anterior is null)
        {
            return Fallida("No hay una versión anterior instalada.");
        }

        if (_instalador.HayInstanciasEnEjecucion())
        {
            return Postergada("Retail está abierto: ciérrelo en esta PC para volver a la versión anterior.");
        }

        _instalador.Activar(anterior);

        if (await _instalador.EjecutarCliAsync(anterior, "estado", cancellationToken) != 0)
        {
            _instalador.Activar(activa);
            return Fallida($"La versión anterior ({anterior}) no puede trabajar con la base actual: se mantuvo la {activa}.");
        }

        return new ResultadoActualizacionDto(
            ResultadoActualizacion.Aplicada,
            $"Se volvió a la versión {anterior}.",
            anterior.ToString());
    }

    private async Task<ResultadoActualizacionDto> EjecutarEnServidorAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        var texto = nueva.ToString();
        var aprobadas = await _registros.FindAsync(
            r => r.Version == texto && r.Estado == EstadoActualizacionEnum.Aprobada,
            cancellationToken);
        var registro = aprobadas.Count > 0 ? aprobadas[0] : null;

        if (registro is null && string.Equals(_politica.Canal, CanalPiloto, StringComparison.OrdinalIgnoreCase))
        {
            // En el piloto no hay aprobación humana (AU-9), pero una versión que ya falló o se canceló no se reintenta
            // sola: solo se auto-aprueba si no existe ningún registro, en cualquier estado, para esa versión.
            var existentes = await _registros.FindAsync(r => r.Version == texto, cancellationToken);
            if (existentes.Count == 0)
            {
                registro = RegistroActualizacion.AprobarAutomaticamente(nueva, Ahora());
                await _registros.AddAsync(registro, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }
        }

        if (registro is null)
        {
            return Postergada($"La versión {nueva} está disponible. Esperando la aprobación de un Gerente.");
        }

        if (!registro.EstaListaParaAplicar(Ahora()))
        {
            return Postergada(
                $"La versión {nueva} está aprobada para {registro.FechaProgramadaUtc:yyyy-MM-dd HH:mm} UTC.");
        }

        var sesiones = await _sesiones.ContarSesionesVigentesExceptoAsync(0, cancellationToken);
        if (sesiones > 0)
        {
            return Postergada($"Hay {sesiones} sesiones abiertas: se espera a que cierren para actualizar.");
        }

        // Cualquier falla de (d) a (g) debe quedar registrada: si el registro de la base permaneciera en Aprobada, la
        // tarea reintentaría para siempre y el Gerente nunca vería qué pasó. Solo la cancelación se deja pasar.
        string? error;
        try
        {
            error = await InstalarMigrarYActivarAsync(manifiesto, activa, nueva, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = $"Error inesperado al actualizar a la versión {nueva}: {ex.Message}";
        }

        if (error is not null)
        {
            registro.RegistrarFallo(error, Ahora());
            await _registros.UpdateAsync(registro, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await LevantarMantenimientoAsync(nueva, cancellationToken);

            return Fallida(error);
        }

        registro.RegistrarAplicada(activa, Ahora());
        await _registros.UpdateAsync(registro, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await LevantarMantenimientoAsync(nueva, cancellationToken);
        _instalador.PurgarVersiones(VersionesAConservar);

        return Aplicada(nueva);
    }

    private async Task<string?> InstalarMigrarYActivarAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        var error = await DescargarInstalarYProbarAsync(manifiesto, nueva, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        // La base se migra recién después de la prueba de humo, y el enlace no se mueve hasta que la migración termine
        // (§4.3): una falla acá deja la versión activa intacta.
        if (manifiesto.UltimaMigracion is not null
            && await _instalador.EjecutarCliAsync(nueva, "migrar", cancellationToken) != 0)
        {
            return $"No se pudo migrar la base a la versión {nueva}: la base quedó en la última migración completa; la versión activa no cambió.";
        }

        return await ActivarYVerificarAsync(
            activa,
            nueva,
            "Se volvió a la versión anterior, pero la base ya fue migrada: si la aplicación anterior no abre, "
            + @"restaure la copia PreMigracion con restore-retail.ps1.",
            cancellationToken);
    }

    private async Task<ResultadoActualizacionDto> EjecutarEnTerminalAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        // AU-7: la terminal usa retail_app, sin permisos de esquema. Una app más nueva que la base no puede trabajar.
        if (manifiesto.UltimaMigracion is not null
            && !await _esquema.MigracionAplicadaAsync(manifiesto.UltimaMigracion, cancellationToken))
        {
            return Postergada($"La versión {nueva} está disponible. Esperando que el servidor actualice la base.");
        }

        if (_instalador.HayInstanciasEnEjecucion())
        {
            return Postergada($"La versión {nueva} está disponible. Cierre Retail en esta PC para actualizar.");
        }

        string? error;
        try
        {
            error = await DescargarInstalarYProbarAsync(manifiesto, nueva, cancellationToken)
                ?? await ActivarYVerificarAsync(
                    activa,
                    nueva,
                    "Se volvió a la versión anterior.",
                    cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = $"Error inesperado al actualizar a la versión {nueva}: {ex.Message}";
        }

        if (error is not null)
        {
            return Fallida(error);
        }

        _instalador.PurgarVersiones(VersionesAConservar);

        return Aplicada(nueva);
    }

    /// <summary>
    /// Pasos comunes a servidor y terminal: descarga, verificación de integridad contra el manifiesto firmado, instalación
    /// en su carpeta y prueba de humo del binario nuevo. Devuelve el motivo de la falla, o <c>null</c> si salió bien.
    /// </summary>
    private async Task<string?> DescargarInstalarYProbarAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        var rutaZip = _instalador.ObtenerRutaDescarga(nueva);
        var descarga = await _fuente.DescargarPaqueteAsync(manifiesto.Paquete, rutaZip, cancellationToken);

        // El manifiesto está firmado: si el ZIP no coincide con él, alguien lo alteró o la descarga se cortó.
        if (!string.Equals(descarga.Sha256, manifiesto.Sha256, StringComparison.OrdinalIgnoreCase)
            || descarga.TamanoBytes != manifiesto.TamanoBytes)
        {
            return $"El paquete descargado de la versión {nueva} no coincide con el manifiesto (SHA-256 o tamaño distintos): se descartó.";
        }

        await _instalador.InstalarAsync(nueva, rutaZip, cancellationToken);

        if (await _instalador.EjecutarCliAsync(nueva, "version", cancellationToken) != 0)
        {
            return $"La prueba de humo de la versión {nueva} falló: el binario nuevo no arrancó. No se modificó nada.";
        }

        return null;
    }

    private async Task<string?> ActivarYVerificarAsync(
        VersionProducto activa,
        VersionProducto nueva,
        string mensajeVueltaAtras,
        CancellationToken cancellationToken)
    {
        _instalador.Activar(nueva);

        if (await _instalador.EjecutarCliAsync(nueva, "estado", cancellationToken) != 0)
        {
            _instalador.Activar(activa);
            return $"La versión {nueva} no puede trabajar con la base (estado distinto de cero). {mensajeVueltaAtras}";
        }

        return null;
    }

    /// <summary>
    /// Levanta el aviso de mantenimiento solo si lo programó esta actualización (mismo motivo): otro mantenimiento, por
    /// ejemplo una restauración, no se toca.
    /// </summary>
    private async Task LevantarMantenimientoAsync(VersionProducto version, CancellationToken cancellationToken)
    {
        var mantenimiento = await _sesiones.ObtenerMantenimientoAsync(cancellationToken);
        if (mantenimiento.HayMantenimiento
            && mantenimiento.Motivo == RegistroActualizacion.MotivoMantenimientoPara(version))
        {
            await _sesiones.CancelarMantenimientoAsync(cancellationToken);
        }
    }

    private DateTime Ahora() => _reloj.GetUtcNow().UtcDateTime;

    private static ResultadoActualizacionDto Postergada(string mensaje) =>
        new(ResultadoActualizacion.Postergada, mensaje);

    private static ResultadoActualizacionDto Fallida(string mensaje) =>
        new(ResultadoActualizacion.Fallida, mensaje);

    private static ResultadoActualizacionDto Aplicada(VersionProducto version) =>
        new(ResultadoActualizacion.Aplicada, $"Se actualizó a la versión {version}.", version.ToString());
}
