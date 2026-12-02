using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Monotributo;

/// <summary>Un parámetro del régimen con su valor y la categoría que exige por sí solo (tabla de IU-16).</summary>
/// <param name="Parametro">Ingresos, superficie, energía o alquileres.</param>
/// <param name="Valor">Valor con el que se evaluó: los ingresos de 12 meses o el declarado en el perfil.</param>
/// <param name="CategoriaExigida">Categoría mínima que admite este parámetro; <c>null</c> si supera el máximo de la K.</param>
/// <param name="Excluye">El valor supera el máximo de la categoría K.</param>
/// <param name="EsLimitante">Es el parámetro que determina la categoría que corresponde.</param>
public record ParametroEvaluadoDto(
    ParametroMonotributoEnum Parametro,
    decimal Valor,
    char? CategoriaExigida,
    bool Excluye,
    bool EsLimitante);
