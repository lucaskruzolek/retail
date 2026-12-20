using Retail.Application.DTOs.Gastos;

namespace Retail.Application.Interfaces.Persistence;

/// <summary>
/// Consultas de solo lectura sobre gastos: proyección <c>AsNoTracking</c> a DTOs, con filtros y suma evaluados en
/// SQL Server (Ley 8). Las modificaciones pasan siempre por la raíz <c>Gasto</c> (Ley 2).
/// </summary>
public interface IGastoQueryService
{
    /// <summary>Los gastos vigentes del filtro, del más reciente al más antiguo, con su suma.</summary>
    Task<ListadoGastosDto> ListarAsync(FiltroGastosDto filtro, CancellationToken cancellationToken = default);

    /// <summary>
    /// Suma de los gastos vigentes (factura y remito) con <c>FechaEmision</c> entre <paramref name="desde"/> y
    /// <paramref name="hasta"/>, ambos días incluidos. Alimenta el resultado del período del tablero (G-9).
    /// </summary>
    Task<decimal> ObtenerTotalAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken = default);
}
