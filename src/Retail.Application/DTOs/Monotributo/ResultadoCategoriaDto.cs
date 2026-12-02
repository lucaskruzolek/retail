using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Monotributo;

/// <summary>Categoría que corresponde a un conjunto de parámetros (MM-07).</summary>
/// <param name="Letra">Categoría mínima que admite todos los parámetros; <c>null</c> si queda excluido.</param>
/// <param name="Excluido">Algún parámetro supera el máximo de la categoría K.</param>
/// <param name="ParametroLimitante">El parámetro que exige la categoría más alta.</param>
public record ResultadoCategoriaDto(char? Letra, bool Excluido, ParametroMonotributoEnum ParametroLimitante);
