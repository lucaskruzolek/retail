using Retail.Application.DTOs.Ventas;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Listado de ventas de la pantalla Ventas (IU-15) con el alcance por rol aplicado en Aplicación (VF-13): la UI puede
/// ocultar filtros, pero el servicio es el que decide qué ve cada actor.
/// </summary>
public interface IVentaConsultaService
{
    /// <summary>
    /// Un Gerente consulta con los filtros que pidió. Cualquier otro rol queda limitado al turno abierto de la
    /// terminal de esta PC: se fuerza <see cref="ConsultaVentasDto.IdTurno"/>, se ignoran las fechas y, sin turno
    /// abierto, el resultado es una página vacía.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe o está dado de baja.</exception>
    Task<VentasPaginadasDto> ListarAsync(int idActor, ConsultaVentasDto consulta, CancellationToken cancellationToken = default);
}
