using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Comprobante fiscal de una venta, para la Consola Fiscal (IU-07) y para el resultado de una emisión. La fecha de la
/// venta y el nombre del cliente solo vienen cuando lo arma la consulta de la consola.
/// </summary>
public record class ComprobanteFiscalDto
{
    public required int IdComprobante { get; init; }

    public required int IdVenta { get; init; }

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

    public DateTime? FechaVenta { get; init; }

    public string? ClienteNombre { get; init; }

    /// <summary>Número en el formato impreso <c>PPPPP-NNNNNNNN</c>, o nulo si todavía no tiene número.</summary>
    public string? NumeroFormateado => NumeroComprobante is int numero ? $"{PuntoVenta:D5}-{numero:D8}" : null;
}
