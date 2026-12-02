namespace Retail.Domain.ValueObjects;

/// <summary>
/// Valores de entrada de una categoría de la escala del monotributo (Módulo 5.7): la letra y los cuatro máximos que
/// publica ARCA. Es el insumo con el que <c>EscalaMonotributo</c> crea o actualiza sus categorías internas.
/// </summary>
/// <param name="Letra">Letra de la categoría, de A a K.</param>
/// <param name="TopeIngresos">Ingresos brutos anuales máximos, en pesos.</param>
/// <param name="SuperficieM2">Superficie afectada máxima, en metros cuadrados.</param>
/// <param name="EnergiaKwh">Energía eléctrica anual máxima, en kWh.</param>
/// <param name="Alquileres">Alquileres devengados anuales máximos, en pesos.</param>
public readonly record struct ValoresCategoriaMonotributo(
    char Letra,
    decimal TopeIngresos,
    decimal SuperficieM2,
    decimal EnergiaKwh,
    decimal Alquileres);
