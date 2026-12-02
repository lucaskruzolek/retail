namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Nuevos valores de una escala existente. La fecha de vigencia no se edita: una escala distinta es una escala nueva
/// (MM-04).
/// </summary>
public record class ActualizarEscalaMonotributoDto
{
    public string Fuente { get; init; } = string.Empty;

    public decimal PrecioUnitarioMaximo { get; init; }

    public decimal? PorcentajeComprasExclusion { get; init; }

    public IReadOnlyList<CategoriaMonotributoDto> Categorias { get; init; } = [];
}
