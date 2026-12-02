using Retail.Application.DTOs.Monotributo;
using Retail.Domain.Entities;
using Retail.Domain.ValueObjects;

namespace Retail.Application.UnitTests.TestData;

/// <summary>
/// Escala del monotributo con números redondos para escribir las pruebas a mano: la categoría de la posición <c>n</c>
/// (A = 1 ... K = 11) admite ingresos hasta <c>1.000 × n</c>, superficie <c>10 × n</c>, energía <c>100 × n</c> y
/// alquileres <c>500 × n</c>. Precio unitario máximo 5.000 y compras 80 % del tope de la K (8.800).
/// </summary>
internal static class EscalaMonotributoDePrueba
{
    public const decimal TopeK = 11_000m;

    public const decimal PrecioUnitarioMaximo = 5_000m;

    public static IReadOnlyList<ValoresCategoriaMonotributo> Valores()
    {
        return Enumerable.Range(1, EscalaMonotributo.CantidadCategorias)
            .Select(n => new ValoresCategoriaMonotributo((char)('A' + n - 1), 1_000m * n, 10m * n, 100m * n, 500m * n))
            .ToList();
    }

    public static IReadOnlyList<CategoriaMonotributoDto> Categorias()
    {
        return Valores()
            .Select(v => new CategoriaMonotributoDto(v.Letra, v.TopeIngresos, v.SuperficieM2, v.EnergiaKwh, v.Alquileres))
            .ToList();
    }

    public static EscalaMonotributo Crear(int id, DateOnly vigenteDesde, decimal? porcentajeCompras = 80m)
    {
        var escala = EscalaMonotributo.Crear(vigenteDesde, "Fuente de prueba", PrecioUnitarioMaximo, porcentajeCompras, Valores());
        escala.Id = id;
        return escala;
    }
}
