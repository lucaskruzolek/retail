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

    private readonly IRepository<RegistroActualizacion> _registros;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IUnitOfWork _unitOfWork;
    private readonly LectorManifiesto _lector;
    private readonly IInstaladorVersiones _instalador;
    private readonly IEsquemaBaseDatos _esquema;
    private readonly ISesionesActivas _sesiones;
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
        DateTime fechaProgramadaUtc,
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

        var ahora = _reloj.GetUtcNow().UtcDateTime;
        var registro = RegistroActualizacion.Aprobar(solicitada, fechaProgramadaUtc, actor.Id, actor.NombreUsuario, ahora);
        await _registros.AddAsync(registro, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (avisarTerminales)
        {
            var minutos = (int)Math.Max(0, Math.Ceiling((fechaProgramadaUtc - ahora).TotalMinutes));
            await _sesiones.ProgramarMantenimientoAsync(
                minutos,
                RegistroActualizacion.MotivoMantenimientoPara(solicitada),
                idActor,
                cancellationToken);
        }

        return MapToDto(registro);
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
            && mantenimiento.Motivo == RegistroActualizacion.MotivoMantenimientoPara(registro.ObtenerVersion()))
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
