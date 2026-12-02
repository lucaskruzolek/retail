using Retail.Domain.Enums;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Categoría del monotributo que corresponde a los parámetros de un comercio (Módulo 5.7, MM-07).
/// </summary>
/// <param name="Letra">Categoría mínima que admite todos los parámetros; <c>null</c> si el comercio queda excluido.</param>
/// <param name="Excluido">Algún parámetro supera el máximo de la categoría K (art. 20, incisos a y b).</param>
/// <param name="ParametroLimitante">El parámetro que exige la categoría más alta; ante empate, el primero del enum.</param>
public sealed record ResultadoCategoria(char? Letra, bool Excluido, ParametroMonotributoEnum ParametroLimitante);
