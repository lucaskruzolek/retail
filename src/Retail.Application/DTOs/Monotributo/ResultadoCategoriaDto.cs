namespace Retail.Application.DTOs.Monotributo;

/// <summary>Categoría que corresponde a unos ingresos (MM-07 modificada por MM-26).</summary>
/// <param name="Letra">Categoría mínima cuyo tope admite los ingresos; <c>null</c> si queda excluido.</param>
/// <param name="Excluido">Los ingresos superan el tope de la categoría K.</param>
public record ResultadoCategoriaDto(char? Letra, bool Excluido);
