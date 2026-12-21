using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Información de un proveedor o distribuidor mayorista.
/// </summary>
public record class ProveedorDto : BaseDto
{
    public required int IdProveedor { get; init; }
    public required string RazonSocial { get; init; }
    public required string Cuit { get; init; }
    public string? Telefono { get; init; }
    public string? Email { get; init; }

    /// <summary>Recargo porcentual (0 a 100) que el proveedor suma al total de sus facturas.</summary>
    public decimal RecargoFacturaPorcentaje { get; init; }

    /// <summary>Preferencia del proveedor: sugerir categoría y marca a cada ítem del catálogo (M-75).</summary>
    public bool ClasificaCatalogo { get; init; }

    /// <summary>Formato de la última planilla importada; <c>null</c> si nunca se importó.</summary>
    public FormatoPlanillaDto? FormatoPlanilla { get; init; }
}
