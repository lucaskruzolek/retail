namespace Retail.Domain.ValueObjects;

/// <summary>
/// Valores de entrada de una categoría de la escala del monotributo (Módulo 5.7): la letra y el tope de ingresos que
/// publica ARCA. Es el insumo con el que <c>EscalaMonotributo</c> crea o actualiza sus categorías internas. La escala no
/// guarda los máximos de superficie, energía ni alquileres (MM-26).
/// </summary>
/// <param name="Letra">Letra de la categoría, de A a K.</param>
/// <param name="TopeIngresos">Ingresos brutos anuales máximos, en pesos.</param>
public readonly record struct ValoresCategoriaMonotributo(char Letra, decimal TopeIngresos);
