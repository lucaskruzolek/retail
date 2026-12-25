using Retail.Domain.Common;

namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Artículo de la tienda cuyo costo cambió al importar una planilla, con los valores de antes y de después. Una
/// presentación derivada (RF-21) lleva el código del ítem de su artículo de origen, que es el que figura en la planilla.
/// </summary>
public record class CambioPrecioImportadoDto
{
    public required string CodigoProveedor { get; init; }
    public required string Descripcion { get; init; }
    public required decimal CostoAnterior { get; init; }
    public required decimal CostoNuevo { get; init; }
    public required decimal PrecioVentaAnterior { get; init; }
    public required decimal PrecioVentaNuevo { get; init; }

    /// <summary>Variación del costo en porcentaje; nula si el artículo no tenía costo.</summary>
    public decimal? VariacionCosto => CostoAnterior == 0m
        ? null
        : ReglasMonetarias.Redondear((CostoNuevo - CostoAnterior) / CostoAnterior * 100m);

    public bool EsAumento => CostoNuevo > CostoAnterior;
}
