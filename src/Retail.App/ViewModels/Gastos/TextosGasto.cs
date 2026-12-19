using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Gastos;

/// <summary>Textos en castellano de las categorías de gasto (G-3), compartidos por la lista y el formulario.</summary>
public static class TextosGasto
{
    public const string TextoTodas = "Todas las categorías";

    public static string Categoria(CategoriaGastoEnum categoria) => categoria switch
    {
        CategoriaGastoEnum.Insumos => "Insumos",
        CategoriaGastoEnum.ServiciosPublicos => "Servicios públicos",
        CategoriaGastoEnum.Mantenimiento => "Mantenimiento",
        CategoriaGastoEnum.Alquiler => "Alquiler",
        CategoriaGastoEnum.ImpuestosYTasas => "Impuestos y tasas",
        CategoriaGastoEnum.Publicidad => "Publicidad",
        CategoriaGastoEnum.Otros => "Otros",
        _ => categoria.ToString()
    };

    /// <summary>Las categorías en el orden del enum, para el formulario.</summary>
    public static IReadOnlyList<OpcionCategoriaGasto> OpcionesDeCategoria { get; } =
        Enum.GetValues<CategoriaGastoEnum>()
            .Select(c => new OpcionCategoriaGasto(c, Categoria(c)))
            .ToList();

    /// <summary>Las categorías precedidas por "Todas", para el filtro de la lista.</summary>
    public static IReadOnlyList<OpcionCategoriaGasto> OpcionesParaFiltro { get; } =
        new[] { new OpcionCategoriaGasto(null, TextoTodas) }
            .Concat(OpcionesDeCategoria)
            .ToList();
}
