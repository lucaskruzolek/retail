namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Parámetros para corregir a mano un ítem del catálogo de un proveedor (RF-05). No incluye el código: es la clave con
/// que la próxima planilla vuelve a encontrar el ítem.
/// </summary>
public record class ActualizarItemCatalogoDto
{
    public required int IdCatalogoProveedor { get; init; }
    public required string Descripcion { get; init; }
    public required decimal CostoReposicion { get; init; }
    public string? CodigoBarras { get; init; }
    public string? MarcaProveedor { get; init; }
}
