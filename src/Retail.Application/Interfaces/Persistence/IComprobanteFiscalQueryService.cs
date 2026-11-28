using Retail.Application.DTOs.Fiscal;

namespace Retail.Application.Interfaces.Persistence;

/// <summary>
/// Consulta de solo lectura de la Consola Fiscal (IU-07): comprobantes no autorizados con la fecha de su venta y el
/// nombre del cliente, paginados y resueltos en SQL (Ley 8: <c>AsNoTracking</c> y proyección a DTO).
/// </summary>
public interface IComprobanteFiscalQueryService
{
    Task<ComprobantesFiscalesPaginadosDto> ListarNoAutorizadosAsync(
        ConsultaComprobantesFiscalesDto consulta,
        CancellationToken cancellationToken = default);
}
