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

    // Tramo de la barra de progreso que ocupa la descarga, que es lo que más tarda.
    private const int PorcentajeDescarga = 60;

    private readonly IRepository<RegistroActualizacion> _registros;
    private readonly IUnitOfWork _unitOfWork;
    private readonly LectorManifiesto _lector;
    private readonly IFuenteActualizaciones _fuente;
    private readonly IInstaladorVersiones _instalador;
    private readonly IEsquemaBaseDatos _esquema;
    private readonly ISesionesActivas _sesiones;
    private readonly IEquipoServidor _equipoServidor;
    private readonly IRestauracionPreMigracion _restauracion;
    private readonly PoliticaActualizaciones _politica;
    private readonly TimeProvider _reloj;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;

    public AgenteActualizacion(
        IRepository<RegistroActualizacion> registros,
        IUnitOfWork unitOfWork,
        LectorManifiesto lector,
        IFuenteActualizaciones fuente,
        IInstaladorVersiones instalador,
        IEsquemaBaseDatos esquema,
        ISesionesActivas sesiones,
        IEquipoServidor equipoServidor,
        IRestauracionPreMigracion restauracion,
        PoliticaActualizaciones politica,
        TimeProvider reloj,
        Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        _registros = registros ?? throw new ArgumentNullException(nameof(registros));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _lector = lector ?? throw new ArgumentNullException(nameof(lector));
        _fuente = fuente ?? throw new ArgumentNullException(nameof(fuente));
        _instalador = instalador ?? throw new ArgumentNullException(nameof(instalador));
        _esquema = esquema ?? throw new ArgumentNullException(nameof(esquema));
        _sesiones = sesiones ?? throw new ArgumentNullException(nameof(sesiones));
        _equipoServidor = equipoServidor ?? throw new ArgumentNullException(nameof(equipoServidor));
        _restauracion = restauracion ?? throw new ArgumentNullException(nameof(restauracion));
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _esperar = esperar ?? Task.Delay;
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

        Task InformarAsync(int porcentaje, string detalle) =>
            InformarDesdeElServidorAsync(registro, nueva, new ProgresoActualizacionDto(porcentaje, detalle), cancellationToken);

        // Las terminales ya se cerraron o se están cerrando: desde acá ven que el servidor empezó.
        await InformarAsync(0, "Preparando la actualización");
        var inmediata = await EsInmediataAsync(nueva, cancellationToken);

        // Falta mucho: se deja la versión descargada y probada con el local trabajando, y la aplica el ciclo que corresponda.
        if (!inmediata && registro.FechaProgramadaUtc - Ahora() > ParametrosActualizacion.VentanaDeEspera)
        {
            var errorAnticipado = await PrepararAnticipadamenteAsync(manifiesto, nueva, InformarAsync, cancellationToken);
            return errorAnticipado is null
                ? Postergada($"La versión {nueva} está aprobada para {registro.FechaProgramadaUtc:yyyy-MM-dd HH:mm} UTC.")
                : await RegistrarFalloAsync(registro, nueva, errorAnticipado, cancellationToken);
        }

        // Cualquier falla debe quedar registrada: si el registro permaneciera en Aprobada, la tarea reintentaría para
        // siempre y el Gerente nunca vería qué pasó. Solo la cancelación se deja pasar.
        string? error;
        try
        {
            // Lo lento (descargar, verificar y probar) va antes de cerrar a nadie: el corte es solo migrar y activar.
            error = await DescargarInstalarYProbarAsync(manifiesto, nueva, InformarAsync, cancellationToken);
            if (error is null)
            {
                await InformarAsync(70, "Cerrando Retail en las demás terminales");
                var motivoEspera = await CerrarSesionesAsync(registro, nueva, cancellationToken);
                if (motivoEspera is not null)
                {
                    return Postergada(motivoEspera);
                }

                error = await MigrarYActivarAsync(manifiesto, activa, nueva, InformarAsync, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = $"Error inesperado al actualizar a la versión {nueva}: {ex.Message}";
        }

        if (error is not null)
        {
            return await RegistrarFalloAsync(registro, nueva, error, cancellationToken);
        }

        registro.RegistrarAplicada(activa, Ahora());
        await _registros.UpdateAsync(registro, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await LevantarMantenimientoAsync(nueva, cancellationToken);
        _instalador.PurgarVersiones(VersionesAConservar);

        return Aplicada(nueva);
    }

    /// <summary>
    /// "Actualizar ahora": hay un aviso en curso de esta versión. Uno viejo no cuenta: el servidor estuvo apagado y ya puede
    /// haber gente trabajando, así que se le avisa como a una hora programada que se pasó.
    /// </summary>
    private async Task<bool> EsInmediataAsync(VersionProducto nueva, CancellationToken cancellationToken)
    {
        var aviso = await _sesiones.ObtenerMantenimientoAsync(cancellationToken);
        return RegistroActualizacion.EsMotivoEnCurso(aviso.Motivo)
            && RegistroActualizacion.EsMotivoDe(nueva, aviso.Motivo)
            && aviso.AhoraServidorUtc - aviso.ProgramadoParaUtc < ParametrosActualizacion.VigenciaPara(aviso.Motivo);
    }

    /// <summary>
    /// Escribe el paso en el aviso en curso, que ya leen todas las PC. Antes de la hora programada no informa: las terminales
    /// siguen trabajando y no deben cerrarse. Informar nunca hace fallar la actualización.
    /// </summary>
    private async Task InformarDesdeElServidorAsync(
        RegistroActualizacion registro,
        VersionProducto nueva,
        ProgresoActualizacionDto progreso,
        CancellationToken cancellationToken)
    {
        try
        {
            if (await EsInmediataAsync(nueva, cancellationToken))
            {
                await _sesiones.ProgramarMantenimientoAsync(
                    0,
                    RegistroActualizacion.MotivoEnCursoPara(nueva, progreso.ToString()),
                    registro.IdUsuarioAprobo,
                    cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // La base puede no responder mientras se migra o se restaura: el próximo paso lo vuelve a intentar.
        }
    }

    private Task InformarEnEstaPcAsync(int porcentaje, string detalle)
    {
        _instalador.InformarProgreso(new ProgresoActualizacionDto(porcentaje, detalle).ToString());
        return Task.CompletedTask;
    }

    /// <summary>
    /// Espera la hora programada y a que las terminales se cierren solas; vencida la gracia, borra las sesiones que queden
    /// (AU-20). Al volver con <c>null</c> no hay nadie conectado y el aviso "en curso" impide que alguien entre. Si no se debe
    /// actualizar ahora, devuelve el motivo.
    /// </summary>
    private async Task<string?> CerrarSesionesAsync(
        RegistroActualizacion registro,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        var forzar = registro.AprobadaPorUnaPersona;
        var hora = registro.FechaProgramadaUtc;
        var sesiones = await _sesiones.ContarSesionesVigentesExceptoAsync(0, cancellationToken);

        if (await EsInmediataAsync(nueva, cancellationToken))
        {
            // Las terminales ya tienen la orden de cerrarse: solo se espera a las que falten.
            hora = Ahora();
        }
        else if (forzar && sesiones > 0 && Ahora() > hora + ParametrosActualizacion.GraciaCierreForzado)
        {
            // El servidor estuvo apagado a la hora programada y ya hay gente trabajando: se les vuelve a avisar en lugar de
            // cerrarlos de golpe.
            var margen = ParametrosActualizacion.MargenConTerminales;
            await _sesiones.ProgramarMantenimientoAsync(
                (int)margen.TotalMinutes,
                RegistroActualizacion.MotivoMantenimientoPara(nueva),
                registro.IdUsuarioAprobo,
                cancellationToken);
            hora = Ahora() + margen;
        }

        while (Ahora() < hora
            || (forzar && sesiones > 0 && Ahora() < hora + ParametrosActualizacion.GraciaCierreForzado))
        {
            await _esperar(ParametrosActualizacion.IntervaloDeSondeo, cancellationToken);
            if (!await SigueAprobadaAsync(registro.Id, cancellationToken))
            {
                return $"Se canceló la actualización a la versión {nueva}.";
            }

            sesiones = await _sesiones.ContarSesionesVigentesExceptoAsync(0, cancellationToken);
        }

        if (!forzar && sesiones > 0)
        {
            return MensajeSesionesAbiertas(sesiones);
        }

        // Primero el aviso y después el recuento: ver SesionService.IniciarAsync, que lo hace en el orden inverso.
        await _sesiones.ProgramarMantenimientoAsync(
            0,
            RegistroActualizacion.MotivoEnCursoPara(
                nueva,
                new ProgresoActualizacionDto(75, "Cerrando las sesiones que quedan").ToString()),
            registro.IdUsuarioAprobo,
            cancellationToken);

        if (forzar)
        {
            await _sesiones.CerrarTodasAsync(cancellationToken);
            return null;
        }

        sesiones = await _sesiones.ContarSesionesVigentesExceptoAsync(0, cancellationToken);
        if (sesiones == 0)
        {
            return null;
        }

        await LevantarMantenimientoAsync(nueva, cancellationToken);
        return MensajeSesionesAbiertas(sesiones);
    }

    /// <summary>
    /// La condición se evalúa en SQL, así que ve la cancelación aunque el registro ya esté cargado en este contexto.
    /// </summary>
    private async Task<bool> SigueAprobadaAsync(int idRegistro, CancellationToken cancellationToken)
    {
        var aprobadas = await _registros.FindAsync(
            r => r.Id == idRegistro && r.Estado == EstadoActualizacionEnum.Aprobada,
            cancellationToken);
        return aprobadas.Count > 0;
    }

    private async Task<ResultadoActualizacionDto> RegistrarFalloAsync(
        RegistroActualizacion registro,
        VersionProducto nueva,
        string error,
        CancellationToken cancellationToken)
    {
        registro.RegistrarFallo(error, Ahora());
        await _registros.UpdateAsync(registro, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await LevantarMantenimientoAsync(nueva, cancellationToken);

        return Fallida(error);
    }

    private static string MensajeSesionesAbiertas(int sesiones) =>
        $"Hay {sesiones} sesiones abiertas: se espera a que cierren para actualizar.";

    /// <summary>
    /// Migra y activa. Ante cualquier falla deja la PC como estaba: la versión anterior activa y la base restaurada (AU-22).
    /// </summary>
    private async Task<string?> MigrarYActivarAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        Func<int, string, Task> informar,
        CancellationToken cancellationToken)
    {
        var inicio = Ahora();
        string? error;
        try
        {
            error = await IntentarMigrarYActivarAsync(manifiesto, activa, nueva, informar, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = $"Error inesperado al actualizar a la versión {nueva}: {ex.Message}";
        }

        if (error is null)
        {
            return null;
        }

        await informar(95, "Algo falló: se vuelve a la versión anterior");
        return $"{error} {await VolverAtrasAsync(activa, inicio, cancellationToken)}";
    }

    private async Task<string> VolverAtrasAsync(VersionProducto activa, DateTime inicioUtc, CancellationToken cancellationToken)
    {
        try
        {
            if (_instalador.ObtenerVersionActiva() != activa)
            {
                _instalador.Activar(activa);
            }

            return await _restauracion.RestaurarAsync(inicioUtc, cancellationToken)
                ? $"Se restauró la base al momento previo y sigue activa la versión {activa}."
                : $"La base no se modificó y sigue activa la versión {activa}.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"No se pudo volver atrás automáticamente ({ex.Message}): restaure la copia PreMigracion con restore-retail.ps1.";
        }
    }

    private async Task<string?> IntentarMigrarYActivarAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        Func<int, string, Task> informar,
        CancellationToken cancellationToken)
    {
        // La base se migra recién después de la prueba de humo, y el enlace no se mueve hasta que la migración termine (§4.3).
        if (manifiesto.UltimaMigracion is not null)
        {
            await informar(80, "Haciendo la copia de seguridad y actualizando la base de datos");
            if (await _instalador.EjecutarCliAsync(nueva, "migrar", cancellationToken) != 0)
            {
                return $"No se pudo migrar la base a la versión {nueva}.";
            }
        }

        return await ActivarYVerificarAsync(activa, nueva, informar, cancellationToken);
    }

    private async Task<ResultadoActualizacionDto> EjecutarEnTerminalAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ActualizarTerminalAsync(manifiesto, activa, nueva, cancellationToken);
        }
        finally
        {
            _instalador.InformarProgreso(null);
        }
    }

    private async Task<ResultadoActualizacionDto> ActualizarTerminalAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto activa,
        VersionProducto nueva,
        CancellationToken cancellationToken)
    {
        // AU-7: la terminal usa retail_app, sin permisos de esquema. Una app más nueva que la base no puede trabajar.
        if (manifiesto.UltimaMigracion is not null
            && !await _esquema.MigracionAplicadaAsync(manifiesto.UltimaMigracion, cancellationToken))
        {
            // Mientras tanto se la deja descargada: cuando el servidor termine, acá solo falta cambiar el enlace.
            await PrepararAnticipadamenteAsync(manifiesto, nueva, InformarEnEstaPcAsync, cancellationToken);
            return Postergada($"La versión {nueva} está disponible. Esperando que el servidor actualice la base.");
        }

        if (_instalador.HayInstanciasEnEjecucion())
        {
            await PrepararAnticipadamenteAsync(manifiesto, nueva, InformarEnEstaPcAsync, cancellationToken);
        }

        // La aplicación pide la tarea justo antes de terminar: se le da un momento para que acabe de cerrarse.
        if (!await EsperarCierreDeRetailAsync(cancellationToken))
        {
            return Postergada($"La versión {nueva} está disponible. Cierre Retail en esta PC para actualizar.");
        }

        string? error;
        try
        {
            error = await DescargarInstalarYProbarAsync(manifiesto, nueva, InformarEnEstaPcAsync, cancellationToken)
                ?? await ActivarYVerificarAsync(activa, nueva, InformarEnEstaPcAsync, cancellationToken);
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

    private async Task<bool> EsperarCierreDeRetailAsync(CancellationToken cancellationToken)
    {
        var limite = Ahora() + ParametrosActualizacion.EsperaCierreDeRetail;
        while (_instalador.HayInstanciasEnEjecucion())
        {
            if (Ahora() >= limite)
            {
                return false;
            }

            await _esperar(ParametrosActualizacion.IntervaloDeSondeo, cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// Prepara la versión antes de poder aplicarla. Un corte de red no es una falla (el próximo ciclo reintenta); un paquete
    /// alterado o un binario que no arranca sí, y se devuelve el motivo.
    /// </summary>
    private async Task<string?> PrepararAnticipadamenteAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto nueva,
        Func<int, string, Task> informar,
        CancellationToken cancellationToken)
    {
        try
        {
            return await DescargarInstalarYProbarAsync(manifiesto, nueva, informar, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// Pasos comunes a servidor y terminal: descarga, verificación de integridad contra el manifiesto firmado, instalación
    /// en su carpeta y prueba de humo del binario nuevo. Devuelve el motivo de la falla, o <c>null</c> si salió bien.
    /// </summary>
    private async Task<string?> DescargarInstalarYProbarAsync(
        ManifiestoActualizacionDto manifiesto,
        VersionProducto nueva,
        Func<int, string, Task> informar,
        CancellationToken cancellationToken)
    {
        // Ya preparada en un ciclo anterior: alcanza con comprobar que el binario arranca.
        if (_instalador.EstaInstalada(nueva)
            && await _instalador.EjecutarCliAsync(nueva, "version", cancellationToken) == 0)
        {
            return null;
        }

        var rutaZip = _instalador.ObtenerRutaDescarga(nueva);
        await informar(0, "Descargando la versión nueva");
        var descarga = await _fuente.DescargarPaqueteAsync(
            manifiesto.Paquete,
            rutaZip,
            CrearAvisoDeDescarga(manifiesto.TamanoBytes, informar),
            cancellationToken);

        // El manifiesto está firmado: si el ZIP no coincide con él, alguien lo alteró o la descarga se cortó.
        if (!string.Equals(descarga.Sha256, manifiesto.Sha256, StringComparison.OrdinalIgnoreCase)
            || descarga.TamanoBytes != manifiesto.TamanoBytes)
        {
            return $"El paquete descargado de la versión {nueva} no coincide con el manifiesto (SHA-256 o tamaño distintos): se descartó.";
        }

        await informar(PorcentajeDescarga, "Instalando los archivos");
        await _instalador.InstalarAsync(nueva, rutaZip, cancellationToken);

        await informar(65, "Comprobando la versión nueva");
        if (await _instalador.EjecutarCliAsync(nueva, "version", cancellationToken) != 0)
        {
            return $"La prueba de humo de la versión {nueva} falló: el binario nuevo no arrancó. No se modificó nada.";
        }

        return null;
    }

    /// <summary>
    /// La descarga ocupa el primer tramo de la barra. Solo informa cuando cambia el porcentaje: son a lo sumo 60 escrituras.
    /// </summary>
    private static Func<long, Task> CrearAvisoDeDescarga(long tamanoBytes, Func<int, string, Task> informar)
    {
        const long BytesPorMb = 1024 * 1024;
        var ultimo = 0;
        return bytes =>
        {
            var porcentaje = (int)Math.Min(PorcentajeDescarga, bytes * PorcentajeDescarga / Math.Max(1, tamanoBytes));
            if (porcentaje == ultimo)
            {
                return Task.CompletedTask;
            }

            ultimo = porcentaje;
            return informar(
                porcentaje,
                $"Descargando la versión nueva ({bytes / BytesPorMb} de {tamanoBytes / BytesPorMb} MB)");
        };
    }

    private async Task<string?> ActivarYVerificarAsync(
        VersionProducto activa,
        VersionProducto nueva,
        Func<int, string, Task> informar,
        CancellationToken cancellationToken)
    {
        await informar(90, "Activando la versión nueva");
        _instalador.Activar(nueva);

        if (await _instalador.EjecutarCliAsync(nueva, "estado", cancellationToken) != 0)
        {
            _instalador.Activar(activa);
            return $"La versión {nueva} no puede trabajar con la base (estado distinto de cero). Se volvió a la versión {activa}.";
        }

        return null;
    }

    /// <summary>
    /// Levanta el aviso de mantenimiento solo si lo programó esta actualización (mismo motivo, programada o en curso): otro mantenimiento, por
    /// ejemplo una restauración, no se toca.
    /// </summary>
    private async Task LevantarMantenimientoAsync(VersionProducto version, CancellationToken cancellationToken)
    {
        var mantenimiento = await _sesiones.ObtenerMantenimientoAsync(cancellationToken);
        if (mantenimiento.HayMantenimiento
            && RegistroActualizacion.EsMotivoDe(version, mantenimiento.Motivo))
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
