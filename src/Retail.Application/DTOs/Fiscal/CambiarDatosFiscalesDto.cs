using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>Cambio de los datos fiscales del comercio, que solo hace el Gerente (FE-04).</summary>
public record class CambiarDatosFiscalesDto
{
    public required CondicionFiscalEmisorEnum CondicionFiscalEmisor { get; init; }

    public required string CuitEmisor { get; init; }

    public required decimal TopeConsumidorFinalAnonimo { get; init; }
}
