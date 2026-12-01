using Retail.Domain.Enums;

namespace Retail.App.Services;

/// <summary>
/// Lo que el modal de cobro necesita saber de la configuración fiscal para el check <i>Facturar</i> (VF-03, VF-04):
/// si la facturación está activa (hay CUIT) y la política del comercio que guía la sugerencia.
/// </summary>
public sealed record OpcionesFacturacionCobro(bool FacturacionActiva, PoliticaFacturacionEnum Politica)
{
    /// <summary>Sin facturación: el modal no muestra el check y el cobro no factura.</summary>
    public static OpcionesFacturacionCobro Inactiva { get; } = new(false, PoliticaFacturacionEnum.SiempreFacturar);
}
