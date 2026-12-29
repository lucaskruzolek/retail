using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Liquidación anterior de un cliente, con el estado de su factura.</summary>
public record class LiquidacionFilaDto
{
    public required int IdLiquidacion { get; init; }

    /// <summary>Instante UTC.</summary>
    public required DateTime FechaHora { get; init; }

    public required int CantidadVentas { get; init; }

    public required ModoPrecioLiquidacionEnum ModoPrecio { get; init; }

    public required decimal Total { get; init; }

    public required decimal TotalFacturable { get; init; }

    /// <summary>Estado del comprobante, o <c>null</c> si no se facturó.</summary>
    public EstadoComprobanteFiscalEnum? EstadoComprobante { get; init; }

    public string? NumeroComprobante { get; init; }
}
