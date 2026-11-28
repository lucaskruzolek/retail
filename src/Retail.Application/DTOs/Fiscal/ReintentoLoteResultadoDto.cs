namespace Retail.Application.DTOs.Fiscal;

/// <summary>Resumen del reintento en lote de la Consola Fiscal (RF-18, FE-23).</summary>
public record class ReintentoLoteResultadoDto
{
    public required int TotalProcesados { get; init; }

    public required int TotalAutorizados { get; init; }

    public required int TotalRechazados { get; init; }

    /// <summary>Quedaron sin autorizar por una falla de comunicación (<c>PendienteDeEmision</c> o <c>Incierto</c>).</summary>
    public required int TotalSinResolver { get; init; }

    public required IReadOnlyList<ComprobanteFiscalDto> ComprobantesActualizados { get; init; }
}
