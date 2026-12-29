using Retail.Application.DTOs.Proveedores;

namespace Retail.Application.DTOs.Compras;

/// <summary>
/// Resultado del buscador de Compras sobre el catálogo del proveedor: un artículo que la tienda ya tiene
/// (<see cref="Articulo"/>) o un ítem del catálogo que todavía no es artículo (<see cref="ItemCatalogo"/>).
/// Exactamente uno de los dos tiene valor.
/// </summary>
public record class ResultadoBusquedaCompraDto
{
    public ArticuloParaCompraDto? Articulo { get; init; }

    public CatalogoProveedorDto? ItemCatalogo { get; init; }

    /// <summary>El producto no está en la tienda: hay que darlo de alta para comprarlo.</summary>
    public bool EsNuevo => Articulo is null;

    public string Descripcion => Articulo?.Descripcion ?? ItemCatalogo?.DescripcionProveedor ?? string.Empty;

    /// <summary>Código de barras; si no tiene, el código del proveedor de un ítem nuevo.</summary>
    public string? Codigo => Articulo is not null
        ? Articulo.CodigoBarras
        : string.IsNullOrWhiteSpace(ItemCatalogo?.CodigoBarras) ? ItemCatalogo?.CodigoProveedor : ItemCatalogo.CodigoBarras;

    /// <summary>Costo vigente del artículo, o el de la lista del proveedor si es nuevo.</summary>
    public decimal Costo => Articulo?.CostoReposicion ?? ItemCatalogo?.CostoReposicion ?? 0m;

    public string EtiquetaCosto => EsNuevo ? "Precio de lista" : "Costo actual";
}
