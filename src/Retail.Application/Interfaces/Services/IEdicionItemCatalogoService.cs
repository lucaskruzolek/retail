using Retail.Application.DTOs.Proveedores;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Corrección manual de un ítem del catálogo de un proveedor (RF-05).
/// </summary>
public interface IEdicionItemCatalogoService
{
    /// <summary>
    /// Guarda los datos corregidos. Si el ítem es la fuente principal de un artículo, un costo nuevo recalcula su precio
    /// y el de sus presentaciones, en la misma unidad de trabajo.
    /// </summary>
    Task ActualizarAsync(ActualizarItemCatalogoDto dto, CancellationToken cancellationToken = default);
}
