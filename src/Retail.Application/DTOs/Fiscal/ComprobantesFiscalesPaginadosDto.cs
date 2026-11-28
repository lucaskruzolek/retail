using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>Página de comprobantes no autorizados de la Consola Fiscal.</summary>
public record class ComprobantesFiscalesPaginadosDto : BaseDto
{
    public IReadOnlyList<ComprobanteFiscalDto> Items { get; init; } = Array.Empty<ComprobanteFiscalDto>();

    public int TotalRegistros { get; init; }

    public int PaginaActual { get; init; }

    public int TamanoPagina { get; init; }

    public int TotalPaginas => Math.Max(1, (int)Math.Ceiling((double)TotalRegistros / Math.Max(1, TamanoPagina)));
}
