using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>Datos del emisor que lleva la factura en PDF (VF-14), tomados de <c>ConfiguracionComercial</c>.</summary>
public record class EmisorFacturaDto
{
    public required string RazonSocial { get; init; }

    public required string DomicilioComercial { get; init; }

    public required string Cuit { get; init; }

    public required CondicionFiscalEmisorEnum CondicionFiscal { get; init; }

    public required string IngresosBrutos { get; init; }

    public required DateOnly InicioActividades { get; init; }
}
