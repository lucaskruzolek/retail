using Retail.Application.DTOs.Liquidaciones;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Interfaces.Persistence;

/// <summary>Lecturas de la liquidación de cuenta corriente, resueltas en SQL Server sin seguimiento (Ley 8).</summary>
public interface ILiquidacionQueryService
{
    /// <summary>
    /// Ventas de cuenta corriente sin cancelar, de la más antigua a la más nueva, con los precios de catálogo del momento.
    /// </summary>
    Task<IReadOnlyList<VentaALiquidar>> ObtenerPendientesAsync(int idCliente, CancellationToken cancellationToken = default);

    /// <summary>Liquidaciones del cliente, de la más nueva a la más antigua.</summary>
    Task<IReadOnlyList<LiquidacionFilaDto>> ListarAsync(int idCliente, CancellationToken cancellationToken = default);
}
