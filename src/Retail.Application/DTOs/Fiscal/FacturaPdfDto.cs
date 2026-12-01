namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Todo lo que necesita el exportador para dibujar la factura en PDF de un comprobante autorizado (VF-16, VF-17):
/// emisor, comprobante, receptor, renglones y el desglose de IVA calculado con <c>DesgloseIva</c>, el mismo del ticket
/// fiscal. En la Factura C el desglose es solo el total (sin alícuotas).
/// </summary>
public record class FacturaPdfDto
{
    public required EmisorFacturaDto Emisor { get; init; }

    /// <summary>Tipo, punto de venta, número, fecha, CAE y vencimiento del comprobante autorizado.</summary>
    public required ComprobanteFiscalDto Comprobante { get; init; }

    public required ReceptorFacturaDto Receptor { get; init; }

    public required CondicionVentaFacturaEnum CondicionVenta { get; init; }

    public required IReadOnlyList<RenglonFacturaDto> Renglones { get; init; }

    /// <summary>Suma de los renglones (IVA incluido), antes del descuento.</summary>
    public required decimal Subtotal { get; init; }

    public required decimal Descuento { get; init; }

    /// <summary>Total del comprobante: <see cref="Subtotal"/> menos <see cref="Descuento"/>.</summary>
    public required decimal Total { get; init; }

    public required decimal ImporteNetoGravado { get; init; }

    public required decimal ImporteExento { get; init; }

    /// <summary>IVA total (en la Factura B es el «IVA contenido», Ley 27.743).</summary>
    public required decimal ImporteIva { get; init; }

    /// <summary>Una fila por alícuota gravada presente. Vacía en la Factura C.</summary>
    public required IReadOnlyList<AlicuotaFacturaDto> Alicuotas { get; init; }

    /// <summary>
    /// Datos crudos para el código QR de la RG 4892 (CUIT, comprobante, receptor y CAE). El armado de la URL vive en
    /// Infraestructura (<c>CodigoQrFiscal</c> usa los códigos de ARCA); el exportador lo reutiliza con estos datos y
    /// solo dibuja la imagen.
    /// </summary>
    public required DatosFiscalesTicketDto DatosQr { get; init; }
}
