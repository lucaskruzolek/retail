using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Casos de uso de Ajustes para las actualizaciones (AU-9, AU-10): consultar, aprobar, cancelar y listar. Aprobar crea
/// el <see cref="RegistroActualizacion"/> que la tarea del servidor lee después para actuar.
/// </summary>
public class ActualizacionService : IActualizacionService
{
    private const string MensajeSoloGerente = "Solo un Gerente puede gestionar las actualizaciones.";

    /// <summary>Retail no pudo iniciar la tarea de esta PC, que es la que actualiza (AU-21).</summary>
    public const string MensajeTareaNoIniciada =
        "No se pudo iniciar la tarea de Windows que actualiza Retail, así que no se cerró nada. En esta PC, abra PowerShell como " +
        @"administrador en C:\Program Files\Retail POS\actual y ejecute .\registrar-tarea-actualizacion.ps1; después vuelva a intentarlo.";

    private readonly IRepository<RegistroActualizacion> _registros;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IUnitOfWork _unitOfWork;
    private readonly LectorManifiesto _lector;
    private readonly IInstaladorVersiones _instalador;
    private readonly IEsquemaBaseDatos _esquema;
    private readonly ISesionesActivas _sesiones;
    private readonly IEquipoServidor _equipoServidor;
    private readonly ITareaActualizacion _tarea;
    private readonly PoliticaActualizaciones _politica;
    private readonly TimeProvider _reloj;

    public ActualizacionService(
        IRepository<RegistroActualizacion> registros,
        IRepository<Usuario> usuarios,
        IUnitOfWork unitOfWork,
        LectorManifiesto lector,
        IInstaladorVersiones instalador,
        IEsquemaBaseDatos esquema,
        ISesionesActivas sesiones,
        IEquipoServidor equipoServidor,
        ITareaActualizacion tarea,
        PoliticaActualizaciones politica,
        TimeProvider reloj)
    {
        _registros = registros ?? throw new ArgumentNullException(nameof(registros));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _lector = lector ?? throw new ArgumentNullException(nameof(lector));
        _instalador = instalador ?? throw new ArgumentNullException(nameof(instalador));
        _esquema = esquema ?? throw new ArgumentNullException(nameof(esquema));
        _sesiones = sesiones ?? throw new ArgumentNullException(nameof(sesiones));
        _equipoServidor = equipoServidor ?? throw new ArgumentNullException(nameof(equipoServidor));
        _tarea = tarea ?? throw new ArgumentNullException(nameof(tarea));
        _politica = politica ?? throw new ArgumentNullException(nameof(politica));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public async Task<ActualizacionDisponibleDto?> ConsultarAsync(CancellationToken cancellationToken = default)
    {
        if (!_politica.Habilitada)
        {
            return null;
        }

        var instalada = ObtenerVersionInstalada();
        var manifiesto = await _lector.LeerAsync(_politica.Canal, cancellationToken);
        var disponible = VersionProducto.Parse(manifiesto.Version);
        var hayVersionNueva = disponible > instalada;

        var requiereMigrar = hayVersionNueva
            && manifiesto.UltimaMigracion is not null
            && !await _esquema.MigracionAplicadaAsync(manifiesto.UltimaMigracion, cancellationToken);

        return new ActualizacionDisponibleDto(
            instalada.ToString(),
            disponible.ToString(),
            manifiesto.Publicado,
            manifiesto.Notas,
            requiereMigrar,
            hayVersionNueva);
    }

    public async Task<RegistroActualizacionDto> AprobarAsync(
        int idActor,
        string version,
        DateTime? fechaProgramadaUtc,
        bool avisarTerminales,
        CancellationToken cancellationToken = default)
    {
        var actor = await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeSoloGerente, cancellationToken);

        var solicitada = VersionProducto.Parse(version);
        var manifiesto = await _lector.LeerAsync(_politica.Canal, cancellationToken);

        // Solo se aprueba lo que el canal ofrece hoy: una versión vieja o inventada no se instala aunque la pida la UI.
        if (solicitada != VersionProducto.Parse(manifiesto.Version))
        {
            throw new DomainException(
                $"La versión {solicitada} ya no es la vigente del canal (ahora es {manifiesto.Version}). Actualice la pantalla.");
        }

        if (solicitada <= ObtenerVersionInstalada())
        {
            throw new DomainException($"La versión {solicitada} no es mayor que la instalada.");
        }

        var pendientes = await _registros.FindAsync(r => r.Estado == EstadoActualizacionEnum.Aprobada, cancellationToken);
        if (pendientes.Count > 0)
        {
            throw new DomainException(
                $"Ya hay una actualización aprobada (versión {pendientes[0].Version}). Cancélela antes de aprobar otra.");
        }

        var inmediata = fechaProgramadaUtc is null;
        var esElServidor = inmediata && (await _equipoServidor.ObtenerAsync(cancellationToken)).EsEstaPc;

        var ahora = _reloj.GetUtcNow().UtcDateTime;
        var programada = fechaProgramadaUtc ?? ahora;
        var registro = RegistroActualizacion.Aprobar(solicitada, programada, actor.Id, actor.NombreUsuario, ahora);
        await _registros.AddAsync(registro, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Si esta PC es el servidor, la tarea descarga ya la versión y se queda esperando la hora; si es una terminal, la
        // deja descargada. Si no se puede iniciar, el ciclo periódico hace lo mismo unos minutos después.
        var tareaIniciada = _tarea.Solicitar();
        if (esElServidor && !tareaIniciada)
        {
            // Cerrar todo sin nadie que actualice dejaría al local sin sistema: se avisa antes de cerrar a nadie.
            registro.RegistrarFallo(MensajeTareaNoIniciada, ahora);
            await _registros.UpdateAsync(registro, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            throw new DomainException(MensajeTareaNoIniciada);
        }

        if (avisarTerminales)
        {
            var minutos = (int)Math.Max(0, Math.Ceiling((programada - ahora).TotalMinutes));
            await _sesiones.ProgramarMantenimientoAsync(
                minutos,
                inmediata
                    ? RegistroActualizacion.MotivoEnCursoPara(solicitada)
                    : RegistroActualizacion.MotivoMantenimientoPara(solicitada),
                idActor,
                cancellationToken);
        }

        return MapToDto(registro);
    }

    public async Task<AvanceActualizacionDto> ObtenerAvanceAsync(CancellationToken cancellationToken = default)
    {
        var mantenimiento = await _sesiones.ObtenerMantenimientoAsync(cancellationToken);
        var activa = _instalador.ObtenerVersionActiva();
        var ultimas = await ListarAsync(1, cancellationToken);

        return new AvanceActualizacionDto(
            mantenimiento.ActualizacionPendiente,
            mantenimiento.ActualizacionEnCurso,
            activa is not null && activa != VersionProducto.Parse(_politica.VersionAplicacion),
            ProgresoActualizacionDto.Interpretar(mantenimiento.ActualizacionPendiente
                ? RegistroActualizacion.ObtenerProgreso(mantenimiento.Motivo)
                : _instalador.LeerProgreso()),
            ultimas.Count > 0 ? ultimas[0].Estado : null,
            ultimas.Count > 0 ? ultimas[0].Detalle : null);
    }

    public async Task CancelarAsync(int idActor, int idRegistro, CancellationToken cancellationToken = default)
    {
        await AutorizacionGerente.ExigirAsync(_usuarios, idActor, MensajeSoloGerente, cancellationToken);

        var registro = await _registros.GetByIdAsync(idRegistro, includeDeleted: false, cancellationToken)
            ?? throw new DomainException("La actualización indicada no existe.");

        registro.Cancelar(_reloj.GetUtcNow().UtcDateTime);
        await _registros.UpdateAsync(registro, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Solo se levanta el aviso que programó esta actualización: otro mantenimiento (por ejemplo, una restauración)
        // no se toca.
        var mantenimiento = await _sesiones.ObtenerMantenimientoAsync(cancellationToken);
        if (mantenimiento.HayMantenimiento
            && RegistroActualizacion.EsMotivoDe(registro.ObtenerVersion(), mantenimiento.Motivo))
        {
            await _sesiones.CancelarMantenimientoAsync(cancellationToken);
        }
    }

    public async Task<IReadOnlyList<RegistroActualizacionDto>> ListarAsync(int cantidad, CancellationToken cancellationToken = default)
    {
        // Mismo mecanismo que el historial de copias: el repositorio genérico no expone paginación y la tabla crece
        // una fila por versión publicada (unas pocas por año), así que ordenar y recortar acá no materializa volumen.
        var registros = await _registros.ListAllAsync(includeDeleted: false, cancellationToken);

        return registros
            .OrderByDescending(r => r.FechaAprobacionUtc)
            .ThenByDescending(r => r.Id)
            .Take(Math.Max(0, cantidad))
            .Select(MapToDto)
            .ToList();
    }

    private VersionProducto ObtenerVersionInstalada() =>
        _instalador.ObtenerVersionActiva() ?? VersionProducto.Parse(_politica.VersionAplicacion);

    private static RegistroActualizacionDto MapToDto(RegistroActualizacion registro) => new()
    {
        IdRegistroActualizacion = registro.Id,
        Version = registro.Version,
        Estado = registro.Estado,
        FechaProgramadaUtc = registro.FechaProgramadaUtc,
        IdUsuarioAprobo = registro.IdUsuarioAprobo,
        NombreUsuarioAprobo = registro.NombreUsuarioAprobo,
        FechaAprobacionUtc = registro.FechaAprobacionUtc,
        FechaFinUtc = registro.FechaFinUtc,
        VersionAnterior = registro.VersionAnterior,
        Detalle = registro.Detalle
    };
}
