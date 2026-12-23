namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Un ítem del catálogo del proveedor a incorporar a la tienda, con su margen y su clasificación confirmada por una
/// persona (Track 6.6, R-7). Lleva también lo que había sugerido el sistema: con eso el servidor deriva el origen de la
/// clasificación (M-34), así que la pantalla no lo declara.
/// </summary>
public record class ItemIncorporacionArticuloDto
{
    /// <summary>
    /// Stock mínimo con el que nace el artículo si la persona no indica otro.
    /// </summary>
    public const int StockMinimoPorDefecto = 5;

    public required int IdCatalogo { get; init; }

    /// <summary>
    /// Código de barras que se suma al que informa el proveedor, que a veces es uno viejo (RF-04): queda como adicional
    /// o, si el proveedor no informa ninguno, como principal. Nulo o vacío, no se suma nada.
    /// </summary>
    public string? CodigoBarrasNuevo { get; init; }

    public required decimal PorcentajeGanancia { get; init; }

    /// <summary>
    /// Precio de venta que la persona fijó a mano; nulo si dejó el que resulta del markup. Con valor, el servidor lo
    /// guarda tal cual (sin política de redondeo) y deriva el markup de él: <see cref="PorcentajeGanancia"/> solo sirve
    /// cuando este campo es nulo.
    /// </summary>
    public decimal? PrecioVentaManual { get; init; }

    /// <summary>
    /// Unidades que ya hay en el local al dar de alta el artículo (inventario inicial). La mercadería que llega con
    /// factura del proveedor no entra por acá: se registra en Compras, que deja trazado el comprobante.
    /// </summary>
    public int StockInicial { get; init; }

    /// <summary>
    /// Umbral de alerta de stock bajo del artículo nuevo.
    /// </summary>
    public int StockMinimo { get; init; } = StockMinimoPorDefecto;

    /// <summary>
    /// El artículo avisa cuando llega al stock mínimo (RF-08). Sin aviso, su stock se cuenta igual.
    /// </summary>
    public bool AvisaStockBajo { get; init; } = true;

    /// <summary>
    /// Categoría confirmada; nula si el artículo queda sin clasificar.
    /// </summary>
    public int? IdCategoria { get; init; }

    /// <summary>
    /// Categoría que había sugerido el sistema (RF-27); nula si no sugirió ninguna.
    /// </summary>
    public int? IdCategoriaSugerida { get; init; }

    /// <summary>
    /// Marca confirmada. Nula con <see cref="SinMarcaConfirmada"/> es "Sin marca" (Track 6.5, D-18); nula sin
    /// confirmar, el artículo queda con la marca sin clasificar.
    /// </summary>
    public int? IdMarca { get; init; }

    /// <summary>
    /// La persona confirmó que el producto no tiene marca (M-7). Solo vale con <see cref="IdMarca"/> nulo.
    /// </summary>
    public bool SinMarcaConfirmada { get; init; }

    /// <summary>
    /// Marca que había sugerido el sistema; nula si no sugirió ninguna.
    /// </summary>
    public int? IdMarcaSugerida { get; init; }
}
