using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Cambio de los datos fiscales del comercio, que solo hace el Gerente (FE-04). La política de facturación y los datos
/// del emisor (Módulo 5.5, VF-02 y VF-14) son opcionales: si no se informan, no cambian. Los datos del emisor van
/// juntos: o se informa alguno y entonces los cuatro son obligatorios, o no se informa ninguno.
/// </summary>
public record class CambiarDatosFiscalesDto
{
    public required CondicionFiscalEmisorEnum CondicionFiscalEmisor { get; init; }

    public required string CuitEmisor { get; init; }

    public required decimal TopeConsumidorFinalAnonimo { get; init; }

    /// <summary>Política con la que el cobro sugiere facturar (VF-02). <c>null</c>: no cambia.</summary>
    public PoliticaFacturacionEnum? PoliticaFacturacion { get; init; }

    public string? RazonSocialEmisor { get; init; }

    public string? DomicilioComercialEmisor { get; init; }

    public string? IngresosBrutosEmisor { get; init; }

    public DateOnly? InicioActividadesEmisor { get; init; }

    /// <summary>Indica que el cambio trae datos del emisor (alguno de los cuatro está informado).</summary>
    public bool InformaDatosEmisor =>
        !string.IsNullOrWhiteSpace(RazonSocialEmisor)
        || !string.IsNullOrWhiteSpace(DomicilioComercialEmisor)
        || !string.IsNullOrWhiteSpace(IngresosBrutosEmisor)
        || InicioActividadesEmisor is not null;
}
