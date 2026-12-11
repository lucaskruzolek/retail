namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Una categoría de la escala del monotributo: la letra y el tope de ingresos que publica ARCA (MM-02). La escala no
/// guarda los máximos de superficie, energía ni alquileres (MM-26).
/// </summary>
/// <param name="Letra">Letra de la categoría, de A a K.</param>
/// <param name="TopeIngresos">Ingresos brutos anuales máximos, en pesos.</param>
public record CategoriaMonotributoDto(char Letra, decimal TopeIngresos);
