namespace Retail.Domain.Enums;

/// <summary>
/// Tipos de comprobante fiscal que emite el comercio (Módulo 5.2, FE-05). La traducción al <c>CbteTipo</c> de ARCA
/// vive en la capa anticorrupción.
/// </summary>
public enum TipoComprobanteFiscalEnum
{
    /// <summary>Factura A: emisor Responsable Inscripto a receptor Responsable Inscripto; discrimina IVA.</summary>
    FacturaA = 1,

    /// <summary>Factura B: emisor Responsable Inscripto a cualquier otro receptor; discrimina IVA.</summary>
    FacturaB = 2,

    /// <summary>Factura C: emisor Monotributista; no discrimina IVA.</summary>
    FacturaC = 3
}
