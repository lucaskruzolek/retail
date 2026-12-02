namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Perfil del monotributo que declara el comercio (MM-06): la categoría en la que está inscripto y los tres parámetros
/// que ninguna operación del sistema produce.
/// </summary>
/// <param name="Categoria">Letra de la categoría declarada, de A a K.</param>
/// <param name="SuperficieM2">Superficie afectada a la actividad, en m².</param>
/// <param name="EnergiaKwh">Energía eléctrica consumida en el año, en kWh.</param>
/// <param name="Alquileres">Alquileres devengados en el año, en pesos.</param>
public record PerfilMonotributoDto(char Categoria, decimal SuperficieM2, decimal EnergiaKwh, decimal Alquileres);
