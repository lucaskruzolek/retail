namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Venta de cuenta corriente sin cancelar.</summary>
public record class VentaPendienteDto
{
    public required int IdVenta { get; init; }

    /// <summary>Instante UTC de la venta.</summary>
    public required DateTime FechaHora { get; init; }

    public required decimal ImporteOriginal { get; init; }

    public required decimal ImporteActualizado { get; init; }

    /// <summary>Se cobra a su importe original y queda fuera de la factura única (LQ-18).</summary>
    public required bool SoloCobro { get; init; }

    /// <summary>La venta ya tiene su propio comprobante fiscal.</summary>
    public required bool TieneComprobante { get; init; }

    public required IReadOnlyList<ArticuloPendienteDto> Articulos { get; init; }
}
