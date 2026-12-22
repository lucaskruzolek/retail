using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Retail.Application.DTOs.Common;

namespace Retail.App.ViewModels.Ventas;

/// <summary>
/// Modelo observable para cada línea de artículo dentro de la grilla de mostrador (POS).
/// Provee formateo monoespaciado contable y reactividad de cantidades y subtotales.
/// </summary>
public partial class ItemVentaPosViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    [ObservableProperty]
    private int _numeroItem;

    [ObservableProperty]
    private int _idArticulo;

    [ObservableProperty]
    private string? _codigoBarras;

    [ObservableProperty]
    private string _descripcion = string.Empty;

    // El precio puede cambiar después de cargado el ítem: el POS lo actualiza al verificar el ticket (D-14).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrecioUnitarioFormateado))]
    [NotifyPropertyChangedFor(nameof(ImporteBruto))]
    [NotifyPropertyChangedFor(nameof(ImporteBrutoFormateado))]
    [NotifyPropertyChangedFor(nameof(MontoDescuento))]
    [NotifyPropertyChangedFor(nameof(TieneDescuento))]
    [NotifyPropertyChangedFor(nameof(SubtotalItem))]
    [NotifyPropertyChangedFor(nameof(SubtotalItemFormateado))]
    private decimal _precioUnitario;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ImporteBruto))]
    [NotifyPropertyChangedFor(nameof(ImporteBrutoFormateado))]
    [NotifyPropertyChangedFor(nameof(MontoDescuento))]
    [NotifyPropertyChangedFor(nameof(TieneDescuento))]
    [NotifyPropertyChangedFor(nameof(SubtotalItem))]
    [NotifyPropertyChangedFor(nameof(SubtotalItemFormateado))]
    [NotifyPropertyChangedFor(nameof(TieneAlertaStockBajo))]
    private int _cantidad = 1;

    /// <summary>Descuento de la línea completa, o <c>null</c> (DC-02).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MontoDescuento))]
    [NotifyPropertyChangedFor(nameof(TieneDescuento))]
    [NotifyPropertyChangedFor(nameof(TextoDescuento))]
    [NotifyPropertyChangedFor(nameof(SubtotalItem))]
    [NotifyPropertyChangedFor(nameof(SubtotalItemFormateado))]
    private DescuentoDto? _descuento;

    /// <summary>
    /// D-25: la cantidad se puede tipear en la grilla. Un valor menor a 1 se descarta y vuelve el anterior: quitar un
    /// artículo es una acción explícita (papelera o Supr), no el efecto de un 0 tipeado por error.
    /// </summary>
    /// <remarks>
    /// PS-04: si la línea viene de un presupuesto vigente, la cantidad presupuestada es un tope (solo se puede bajar):
    /// un valor mayor se descarta igual que uno menor a 1.
    /// </remarks>
    partial void OnCantidadChanged(int oldValue, int newValue)
    {
        if (newValue < 1 || (CantidadMaxima is { } maxima && newValue > maxima))
        {
            Cantidad = oldValue;
        }
    }

    /// <summary>
    /// Tope de la cantidad (PS-04, I7): lo presupuestado, mientras el presupuesto está vigente. <c>null</c> = sin tope.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneTope))]
    [NotifyPropertyChangedFor(nameof(LimiteCantidad))]
    [NotifyPropertyChangedFor(nameof(TextoTope))]
    private int? _cantidadMaxima;

    /// <summary>La línea viene de un presupuesto recuperado (vigente o vencido).</summary>
    [ObservableProperty]
    private bool _esDePresupuesto;

    public bool TieneTope => CantidadMaxima.HasValue;

    /// <summary>Máximo que admite el selector de cantidad de la grilla (el límite habitual si no hay tope).</summary>
    public int LimiteCantidad => CantidadMaxima ?? LimiteCantidadSinTope;

    public string TextoTope => $"Cantidad presupuestada: {CantidadMaxima}; se puede bajar";

    private const int LimiteCantidadSinTope = 99999;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneAlertaStockBajo))]
    private int _stockActual;

    [ObservableProperty]
    private bool _esServicio;

    public decimal ImporteBruto => Cantidad * PrecioUnitario;

    public decimal MontoDescuento => Descuento?.CalcularSobre(ImporteBruto) ?? 0m;

    public bool TieneDescuento => Descuento is not null;

    public string TextoDescuento => Descuento is null ? string.Empty : $"-{Descuento.Etiqueta}";

    public string ImporteBrutoFormateado => ImporteBruto.ToString("C0", CulturaArgentina);

    /// <summary>Importe neto de la línea (DC-11).</summary>
    public decimal SubtotalItem => ImporteBruto - MontoDescuento;

    public string PrecioUnitarioFormateado => PrecioUnitario.ToString("C0", CulturaArgentina);

    public string SubtotalItemFormateado => SubtotalItem.ToString("C0", CulturaArgentina);

    public string IdentificadorVisual => !string.IsNullOrWhiteSpace(CodigoBarras)
        ? CodigoBarras
        : (EsServicio ? "(Servicio)" : "(Artesanal)");

    public bool TieneAlertaStockBajo => !EsServicio && Cantidad > StockActual;
}
