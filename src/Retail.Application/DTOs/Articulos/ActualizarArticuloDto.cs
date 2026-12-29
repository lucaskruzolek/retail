namespace Retail.Application.DTOs.Articulos;

/// <summary>
/// Parámetros para la modificación de datos y precios de un artículo existente.
/// </summary>
public record class ActualizarArticuloDto
{
    public required int IdArticulo { get; init; }
    public string? CodigoBarras { get; init; }

    /// <summary>Códigos de barras además del principal (RF-04). Es el estado deseado: los ausentes se dan de baja.</summary>
    public IReadOnlyList<string> CodigosAdicionales { get; init; } = [];

    public required string Descripcion { get; init; }
    public int? IdCategoria { get; init; }
    public int? IdMarca { get; init; }
    /// <summary>
    /// La fuente principal (Track 4.3, A-16): tiene que figurar en <see cref="IdsFuentes"/> o ser nula.
    /// </summary>
    public int? IdCatalogoProveedor { get; init; }

    /// <summary>
    /// Estado deseado de las fuentes del artículo (A-19): ítems de catálogo que deben quedar vinculados. El servicio
    /// compara contra la base, vincula los nuevos y libera los ausentes; una lista vacía libera todas las fuentes.
    /// </summary>
    public IReadOnlyList<int> IdsFuentes { get; init; } = [];
    public required decimal CostoReposicion { get; init; }
    public required decimal PorcentajeGanancia { get; init; }
    public required int StockActual { get; init; }
    public required int StockMinimo { get; init; }

    /// <summary>Si participa de las alertas de stock mínimo (RF-08).</summary>
    public required bool AvisaStockBajo { get; init; }
    public required bool EsServicio { get; init; }

    /// <summary>
    /// Precio de venta cargado a mano, mayor a cero. Es obligatorio si <see cref="EsServicio"/>, porque su costo no es
    /// calculable (tinta, electricidad, desgaste). En un producto es opcional: con valor se guarda tal cual, sin la
    /// política de redondeo; nulo, el precio surge del costo y el markup.
    /// </summary>
    public decimal? PrecioVenta { get; init; }
}
