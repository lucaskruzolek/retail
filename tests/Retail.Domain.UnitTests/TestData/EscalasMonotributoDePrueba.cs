using Retail.Domain.Entities;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.UnitTests.TestData;

/// <summary>
/// Escalas del monotributo para las pruebas. La sintética tiene valores redondos y proporcionales a la posición de la
/// letra, para que los bordes de cada categoría se lean a simple vista; la real es la de la sección 13.1 del plan, que
/// verifica que los valores publicados por ARCA cumplen las invariantes del agregado.
/// </summary>
internal static class EscalasMonotributoDePrueba
{
    public static readonly DateOnly Vigencia = new(2026, 8, 1);

    public const string Fuente = "https://arca.gob.ar/monotributo/categorias.asp (consultada el 2026-12-01)";

    /// <summary>
    /// Categoría de posición n (A = 1): tope de ingresos 100·n.
    /// </summary>
    public static List<ValoresCategoriaMonotributo> ValoresSinteticos()
    {
        return Enumerable.Range(1, EscalaMonotributo.CantidadCategorias)
            .Select(n => new ValoresCategoriaMonotributo((char)('A' + n - 1), 100m * n))
            .ToList();
    }

    public static EscalaMonotributo Sintetica(decimal? porcentajeCompras = 80m)
    {
        return EscalaMonotributo.Crear(Vigencia, Fuente, 1_000m, porcentajeCompras, ValoresSinteticos());
    }

    public static List<ValoresCategoriaMonotributo> ValoresReales()
    {
        return
        [
            new('A', 12_009_410.45m),
            new('B', 17_595_182.74m),
            new('C', 24_670_494.31m),
            new('D', 30_628_651.43m),
            new('E', 36_028_231.33m),
            new('F', 45_151_659.41m),
            new('G', 53_995_798.87m),
            new('H', 81_924_660.37m),
            new('I', 91_699_761.90m),
            new('J', 105_012_519.20m),
            new('K', 126_610_838.75m)
        ];
    }
}
