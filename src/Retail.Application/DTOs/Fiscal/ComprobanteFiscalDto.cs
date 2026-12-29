using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Comprobante fiscal de una venta o de una liquidación (LQ-17), para la Consola Fiscal (IU-07) y para el resultado de una emisión. La fecha del
/// cobro y el nombre del cliente solo vienen cuando lo arma la consulta de la consola.
/// </summary>
public record class ComprobanteFiscalDto
{
    public required int IdComprobante { get; init; }

    /// <summary>Venta que documenta, o <c>null</c> si es de una liquidación.</summary>
    public int? IdVenta { get; init; }

    /// <summary>Liquidación de cuenta corriente que documenta, o <c>null</c> si es de una venta.</summary>
    public int? IdLiquidacion { get; init; }

    public required TipoComprobanteFiscalEnum TipoComprobante { get; init; }

    public required int PuntoVenta { get; init; }

    public int? NumeroComprobante { get; init; }

    public required EstadoComprobanteFiscalEnum Estado { get; init; }

    public string? Cae { get; init; }

    public DateOnly? FechaVtoCae { get; init; }

    public DateOnly? FechaComprobante { get; init; }

    public required decimal ImporteTotal { get; init; }

    public string? MotivoUltimoError { get; init; }

    public required int CantidadIntentos { get; init; }

    public DateTime? FechaUltimoIntento { get; init; }

    /// <summary>Fecha de la venta o de la liquidación.</summary>
    public DateTime? FechaVenta { get; init; }

    public string? ClienteNombre { get; init; }

    /// <summary>Número en el formato impreso <c>PPPPP-NNNNNNNN</c>, o nulo si todavía no tiene número.</summary>
    public string? NumeroFormateado => NumeroComprobante is int numero ? $"{PuntoVenta:D5}-{numero:D8}" : null;
}
