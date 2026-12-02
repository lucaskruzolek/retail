namespace Retail.Application.DTOs.Monotributo;

/// <summary>Escala del monotributo vigente desde una fecha, con sus once categorías (MM-02, MM-04).</summary>
public record class EscalaMonotributoDto
{
    public required int Id { get; init; }

    public required DateOnly VigenteDesde { get; init; }

    public required string Fuente { get; init; }

    public required decimal PrecioUnitarioMaximo { get; init; }

    /// <summary>Porcentaje del tope de la K para la causal de compras (MM-14); <c>null</c> si el control no se usa.</summary>
    public decimal? PorcentajeComprasExclusion { get; init; }

    public required IReadOnlyList<CategoriaMonotributoDto> Categorias { get; init; }
}
