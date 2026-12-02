namespace Retail.Application.DTOs.Monotributo;

/// <summary>Una categoría de la escala del monotributo: la letra y los cuatro máximos que publica ARCA (MM-02).</summary>
/// <param name="Letra">Letra de la categoría, de A a K.</param>
/// <param name="TopeIngresos">Ingresos brutos anuales máximos, en pesos.</param>
/// <param name="SuperficieM2">Superficie afectada máxima, en metros cuadrados.</param>
/// <param name="EnergiaKwh">Energía eléctrica anual máxima, en kWh.</param>
/// <param name="Alquileres">Alquileres devengados anuales máximos, en pesos.</param>
public record CategoriaMonotributoDto(char Letra, decimal TopeIngresos, decimal SuperficieM2, decimal EnergiaKwh, decimal Alquileres);
