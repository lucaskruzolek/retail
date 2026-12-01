using Retail.Application.DTOs.Fiscal;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Genera la factura en PDF A4 de un comprobante autorizado (VF-16, RF-33). Escribe el archivo en la ruta que eligió
/// el operador.
/// </summary>
public interface IExportadorFacturaPdf
{
    Task ExportarAsync(FacturaPdfDto factura, string ruta, CancellationToken cancellationToken = default);
}
