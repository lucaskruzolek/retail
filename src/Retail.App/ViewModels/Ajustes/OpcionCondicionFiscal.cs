using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>Una condición fiscal del comercio emisor tal como la muestra el selector de Ajustes (FE-02).</summary>
/// <param name="Valor">Condición del Dominio.</param>
/// <param name="Texto">Nombre legible.</param>
public sealed record OpcionCondicionFiscal(CondicionFiscalEmisorEnum Valor, string Texto)
{
    /// <summary>Las dos condiciones admitidas (FE-02), en el orden del selector.</summary>
    public static IReadOnlyList<OpcionCondicionFiscal> Todas { get; } =
    [
        new(CondicionFiscalEmisorEnum.ResponsableInscripto, "Responsable Inscripto"),
        new(CondicionFiscalEmisorEnum.Monotributo, "Monotributo"),
    ];
}
