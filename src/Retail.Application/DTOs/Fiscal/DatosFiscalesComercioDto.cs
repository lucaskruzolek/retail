using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Datos fiscales del comercio guardados en <c>ConfiguracionComercial</c> (FE-02, FE-03, FE-20).
/// <see cref="FacturacionActiva"/> es verdadero cuando hay CUIT cargado (FE-31).
/// </summary>
public record class DatosFiscalesComercioDto
{
    public required CondicionFiscalEmisorEnum CondicionFiscalEmisor { get; init; }

    public string? CuitEmisor { get; init; }

    public required decimal TopeConsumidorFinalAnonimo { get; init; }

    public bool FacturacionActiva => CuitEmisor is not null;
}
