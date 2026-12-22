using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>Una política de facturación tal como la muestra el selector de Ajustes (VF-02).</summary>
/// <param name="Valor">Política del Dominio.</param>
/// <param name="Texto">Nombre legible.</param>
public sealed record OpcionPoliticaFacturacion(PoliticaFacturacionEnum Valor, string Texto)
{
    /// <summary>Las tres políticas (VF-02), en el orden del selector; la primera es la de fábrica.</summary>
    public static IReadOnlyList<OpcionPoliticaFacturacion> Todas { get; } =
    [
        new(PoliticaFacturacionEnum.SiempreFacturar, "Facturar siempre"),
        new(PoliticaFacturacionEnum.SegunMedioDePago, "Según el medio de pago"),
        new(PoliticaFacturacionEnum.Manual, "Manual"),
    ];
}
