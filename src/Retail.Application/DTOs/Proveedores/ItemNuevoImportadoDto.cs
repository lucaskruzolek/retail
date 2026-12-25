namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Ítem que una planilla agregó al catálogo del proveedor, para el detalle de la importación.
/// </summary>
public record class ItemNuevoImportadoDto
{
    public required string CodigoProveedor { get; init; }
    public required string Descripcion { get; init; }
    public required decimal Costo { get; init; }
}
