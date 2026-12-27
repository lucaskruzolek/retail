using Retail.Application.DTOs.Actualizaciones;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Lo que Ajustes necesita para las actualizaciones: consultar la versión disponible, aprobarla o cancelarla (solo un
/// Gerente, AU-9) y ver el historial.
/// </summary>
public interface IActualizacionService
{
    /// <summary>
    /// Compara la versión instalada con la del manifiesto vigente del canal. <c>null</c> si la función está deshabilitada.
    /// Las fallas de red y los manifiestos inválidos se propagan: la pantalla decide cómo avisarlas.
    /// </summary>
    Task<ActualizacionDisponibleDto?> ConsultarAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Aprueba la versión del manifiesto vigente para que la tarea del servidor la aplique a partir de
    /// <paramref name="fechaProgramadaUtc"/>. Llegada la hora se cierran todas las sesiones (AU-20). Con
    /// <paramref name="avisarTerminales"/> programa además el aviso de mantenimiento (MT-12).
    /// <para>
    /// Una fecha nula significa "ahora": las terminales se cierran apenas ven el aviso. Si esta PC es el servidor y su tarea
    /// no se puede iniciar, lanza <c>DomainException</c> sin cerrar a nadie.
    /// </para>
    /// </summary>
    Task<RegistroActualizacionDto> AprobarAsync(
        int idActor,
        string version,
        DateTime? fechaProgramadaUtc,
        bool avisarTerminales,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cómo va la actualización vista desde esta PC. Lo consulta la pantalla de espera y el arranque.
    /// </summary>
    Task<AvanceActualizacionDto> ObtenerAvanceAsync(CancellationToken cancellationToken = default);

    Task CancelarAsync(int idActor, int idRegistro, CancellationToken cancellationToken = default);

    /// <summary>
    /// Los <paramref name="cantidad"/> registros más recientes, del más nuevo al más viejo.
    /// </summary>
    Task<IReadOnlyList<RegistroActualizacionDto>> ListarAsync(int cantidad, CancellationToken cancellationToken = default);
}
