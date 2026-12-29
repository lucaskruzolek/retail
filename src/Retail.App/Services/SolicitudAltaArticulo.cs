using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Proveedores;
using Retail.Domain.Enums;

namespace Retail.App.Services;

/// <summary>
/// Datos con que se abre el alta de un artículo desde otro módulo: las listas del formulario y lo que ya se sabe del
/// producto (el ítem del catálogo del proveedor, o lo escrito en el buscador).
/// </summary>
public sealed record SolicitudAltaArticulo
{
    public required IReadOnlyList<CategoriaDto> Categorias { get; init; }

    public required IReadOnlyList<MarcaDto> Marcas { get; init; }

    public required RedondeoPrecioEnum RedondeoPrecio { get; init; }

    public required decimal PorcentajeGananciaPredeterminado { get; init; }

    /// <summary>Queda como fuente principal del artículo nuevo y completa descripción, código y costo.</summary>
    public CatalogoProveedorDto? ItemCatalogo { get; init; }

    public string? Descripcion { get; init; }

    public string? CodigoBarras { get; init; }

    /// <summary>Aclaración bajo el stock inicial.</summary>
    public string? AvisoStockInicial { get; init; }
}
