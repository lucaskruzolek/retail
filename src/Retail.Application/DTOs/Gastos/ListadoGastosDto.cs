namespace Retail.Application.DTOs.Gastos;

/// <summary>Los gastos del filtro, del más reciente al más antiguo, y su suma calculada en SQL.</summary>
public record class ListadoGastosDto
{
    public required IReadOnlyList<GastoDto> Filas { get; init; }

    public required decimal Total { get; init; }
}
