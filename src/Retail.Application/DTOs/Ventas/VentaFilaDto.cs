using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Ventas;

/// <summary>Una fila del listado de la pantalla Ventas: la venta y el estado de su comprobante (IU-15).</summary>
public record class VentaFilaDto
{
    public required int IdVenta { get; init; }

    /// <summary>Liquidación con la que se factura la venta (RF-39), o <c>null</c> si se factura sola.</summary>
    public int? IdLiquidacion { get; init; }

    public required DateTime Fecha { get; init; }

    /// <summary>Nombre del cliente de la venta, o «Consumidor Final».</summary>
    public required string Cliente { get; init; }

    public required decimal Total { get; init; }

    /// <summary>Medios de pago distintos usados en la venta.</summary>
    public IReadOnlyList<MedioPagoEnum> Medios { get; init; } = [];

    public required EstadoFiscalVentaEnum EstadoFiscal { get; init; }

    public TipoComprobanteFiscalEnum? TipoComprobante { get; init; }

    /// <summary>Número en el formato impreso <c>PPPPP-NNNNNNNN</c>, o nulo si no tiene comprobante o número.</summary>
    public string? NumeroComprobanteFormateado { get; init; }

    public string? Cae { get; init; }

    public required int IdTurno { get; init; }
}
