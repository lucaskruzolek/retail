namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Parámetros para dar de alta a mano un ítem en el catálogo mayorista de un proveedor.
/// </summary>
public record class CrearItemCatalogoDto
{
    public required int IdProveedor { get; init; }
    public required string CodigoProveedor { get; init; }
    public required string Descripcion { get; init; }
    public required decimal CostoReposicion { get; init; }
    public string? CodigoBarras { get; init; }
    public string? RubroProveedor { get; init; }
    public string? CategoriaProveedor { get; init; }
    public string? MarcaProveedor { get; init; }
}
