using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Articulos;

/// <summary>
/// Opción del selector de IVA del formulario de artículo (FE-06): el valor del Dominio y el texto que ve el usuario.
/// El texto vive en la capa de presentación; el enum del Dominio nunca se muestra tal cual.
/// </summary>
public sealed record OpcionTratamientoIva(TratamientoIvaEnum Valor, string Texto)
{
    public static IReadOnlyList<OpcionTratamientoIva> Todas { get; } =
    [
        new(TratamientoIvaEnum.Gravado21, "21 %"),
        new(TratamientoIvaEnum.Gravado10_5, "10,5 %"),
        new(TratamientoIvaEnum.Exento, "Exento (libros, art. 7 de la Ley de IVA)")
    ];
}
