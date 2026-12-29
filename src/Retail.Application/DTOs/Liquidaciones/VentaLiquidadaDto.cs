namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Venta incluida en una liquidación.</summary>
public record class VentaLiquidadaDto
{
    public required int IdVenta { get; init; }

    public required bool SoloCobro { get; init; }

    public required decimal ImporteLiquidado { get; init; }
}
