namespace Retail.Application.DTOs.Ventas;

/// <summary>Una página del listado de ventas (IU-15).</summary>
public record class VentasPaginadasDto
{
    public IReadOnlyList<VentaFilaDto> Items { get; init; } = [];

    /// <summary>Cantidad total de ventas que cumplen el filtro, de todas las páginas.</summary>
    public int Total { get; init; }

    public int Pagina { get; init; } = 1;

    public int TamanoPagina { get; init; } = 20;
}
