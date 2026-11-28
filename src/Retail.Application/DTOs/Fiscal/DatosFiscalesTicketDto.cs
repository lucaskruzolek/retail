using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Datos fiscales que necesita el ticket de una venta con facturación activa (FE-22): el comprobante con su estado,
/// el emisor (FE-03: CUIT y condición salen de <c>ConfiguracionComercial</c>, no de la configuración de la impresora),
/// el receptor que se informó a ARCA y el IVA contenido para la Factura B (Ley 27.743). La impresora decide con
/// <see cref="ComprobanteFiscalDto.Estado"/> si imprime la factura (autorizado) o el comprobante "No válido como
/// factura" (cualquier otro estado).
/// </summary>
public record class DatosFiscalesTicketDto
{
    public required ComprobanteFiscalDto Comprobante { get; init; }

    public required string CuitEmisor { get; init; }

    public required CondicionFiscalEmisorEnum CondicionFiscalEmisor { get; init; }

    /// <summary>Tipo de documento del receptor, o nulo si es un consumidor final anónimo.</summary>
    public TipoDocumentoEnum? ReceptorTipoDocumento { get; init; }

    public string? ReceptorNumeroDocumento { get; init; }

    public required CondicionIvaEnum ReceptorCondicionIva { get; init; }

    /// <summary>IVA incluido en el total, calculado con <c>DesgloseIva</c>. Cero en la Factura C.</summary>
    public required decimal IvaContenido { get; init; }

    /// <summary>Neto gravado del desglose (Factura A: se discrimina). En la Factura C es el total.</summary>
    public decimal ImporteNetoGravado { get; init; }

    /// <summary>Operaciones exentas (libros, FE-06), que la Factura A muestra aparte del neto gravado.</summary>
    public decimal ImporteExento { get; init; }
}
