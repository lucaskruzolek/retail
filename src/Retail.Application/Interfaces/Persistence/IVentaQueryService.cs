using Retail.Application.DTOs.Ventas;

namespace Retail.Application.Interfaces.Persistence;

/// <summary>
/// Consulta de solo lectura del listado de ventas con su estado fiscal (VF-19). La resuelve el motor relacional con
/// una proyección <c>AsNoTracking</c> y paginación en SQL (Ley 8). No aplica el alcance por rol: eso lo hace
/// <c>IVentaConsultaService</c> (VF-13).
/// </summary>
public interface IVentaQueryService
{
    Task<VentasPaginadasDto> ListarAsync(ConsultaVentasDto consulta, CancellationToken cancellationToken = default);
}
