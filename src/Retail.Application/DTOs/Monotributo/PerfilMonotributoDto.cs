namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Perfil del monotributo que declara el comercio (MM-06): la categoría en la que está inscripto. La superficie, la
/// energía y los alquileres no se declaran ni se monitorean (MM-26).
/// </summary>
/// <param name="Categoria">Letra de la categoría declarada, de A a K.</param>
public record PerfilMonotributoDto(char Categoria);
