using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Datos fiscales del comercio guardados en <c>ConfiguracionComercial</c> (FE-02, FE-03, FE-20), la política de
/// facturación (VF-02) y los datos del emisor de la factura en PDF (VF-14).
/// <see cref="FacturacionActiva"/> es verdadero cuando hay CUIT cargado (FE-31).
/// </summary>
public record class DatosFiscalesComercioDto
{
    public required CondicionFiscalEmisorEnum CondicionFiscalEmisor { get; init; }

    public string? CuitEmisor { get; init; }

    public required decimal TopeConsumidorFinalAnonimo { get; init; }

    public bool FacturacionActiva => CuitEmisor is not null;

    public PoliticaFacturacionEnum PoliticaFacturacion { get; init; } = PoliticaFacturacionEnum.SiempreFacturar;

    public string? RazonSocialEmisor { get; init; }

    public string? DomicilioComercialEmisor { get; init; }

    public string? IngresosBrutosEmisor { get; init; }

    public DateOnly? InicioActividadesEmisor { get; init; }

    /// <summary>Los cuatro datos del emisor están cargados: se puede descargar la factura en PDF (VF-15).</summary>
    public bool TieneDatosEmisorCompletos =>
        RazonSocialEmisor is not null
        && DomicilioComercialEmisor is not null
        && IngresosBrutosEmisor is not null
        && InicioActividadesEmisor is not null;
}
