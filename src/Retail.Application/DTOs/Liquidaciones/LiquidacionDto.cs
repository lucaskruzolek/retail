using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Liquidación registrada, con lo necesario para informarla e imprimirla.</summary>
public record class LiquidacionDto
{
    public required int IdLiquidacion { get; init; }

    public required int IdCliente { get; init; }

    public required string ClienteNombre { get; init; }

    /// <summary>Instante UTC.</summary>
    public required DateTime FechaHora { get; init; }

    public required int IdTurno { get; init; }

    public required int IdUsuario { get; init; }

    public required ModoPrecioLiquidacionEnum ModoPrecio { get; init; }

    public required IReadOnlyList<VentaLiquidadaDto> Ventas { get; init; }

    /// <summary>Renglones de la factura única, agrupados como en el PDF.</summary>
    public required IReadOnlyList<RenglonLiquidacionDto> Renglones { get; init; }

    public required decimal TotalOriginal { get; init; }

    public required decimal Total { get; init; }

    public required decimal TotalFacturable { get; init; }

    public required decimal ACuentaAplicado { get; init; }

    /// <summary>Lo cobrado en la operación. Cero si los pagos a cuenta cubrieron todo.</summary>
    public required decimal Cobrado { get; init; }

    /// <summary>Medio de la cobranza, o <c>null</c> si no hizo falta cobrar.</summary>
    public MedioPagoEnum? MedioPago { get; init; }

    public string? Referencia { get; init; }

    /// <summary>Datos de la factura única, o <c>null</c> si la liquidación no tiene comprobante.</summary>
    public DatosFiscalesTicketDto? DatosFiscales { get; init; }

    public decimal Ajuste => Total - TotalOriginal;
}
