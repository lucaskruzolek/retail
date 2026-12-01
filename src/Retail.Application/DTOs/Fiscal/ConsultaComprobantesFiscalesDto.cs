using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Filtro de la Consola Fiscal (IU-07). Sin estados, lista todos los no autorizados (<c>PendienteDeEmision</c>,
/// <c>Incierto</c> y <c>Rechazado</c>).
/// </summary>
public record class ConsultaComprobantesFiscalesDto
{
    public IReadOnlyList<EstadoComprobanteFiscalEnum> Estados { get; init; } = [];

    public int Pagina { get; init; } = 1;

    public int TamanoPagina { get; init; } = 20;
}
