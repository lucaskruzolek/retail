using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Receptor de la factura en PDF. El documento y la condición frente al IVA son la foto del comprobante (la que se
/// informó a ARCA, FE-17); el nombre y el domicilio salen del cliente si existe y sirven solo para mostrar.
/// </summary>
public record class ReceptorFacturaDto
{
    /// <summary>Razón social o nombre del cliente receptor; «Consumidor Final» si es anónimo.</summary>
    public required string Nombre { get; init; }

    public string? DomicilioFiscal { get; init; }

    /// <summary>Tipo de documento del comprobante, o nulo si el receptor es un consumidor final anónimo.</summary>
    public TipoDocumentoEnum? TipoDocumento { get; init; }

    public string? NumeroDocumento { get; init; }

    public required CondicionIvaEnum CondicionIva { get; init; }
}
