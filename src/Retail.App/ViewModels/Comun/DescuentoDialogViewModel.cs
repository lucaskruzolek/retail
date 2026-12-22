using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Retail.Application.DTOs.Common;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.App.ViewModels.Comun;

/// <summary>
/// Diálogo de descuento (RF-38), igual para una línea y para la compra entera: porcentaje o pesos, con vista previa del
/// importe, el descuento y el resultado. El cálculo es el del dominio (<see cref="DescuentoComercial"/>), así la vista
/// previa coincide con lo que el servidor registra.
/// </summary>
public partial class DescuentoDialogViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    private readonly decimal _importe;

    /// <param name="titulo">Título del diálogo: a qué se le aplica el descuento.</param>
    /// <param name="importe">Importe sobre el que se calcula (la línea completa o el subtotal).</param>
    /// <param name="actual">Descuento ya cargado, o <c>null</c>.</param>
    public DescuentoDialogViewModel(string titulo, decimal importe, DescuentoDto? actual)
    {
        Titulo = titulo ?? throw new ArgumentNullException(nameof(titulo));
        _importe = importe;
        TieneDescuentoActual = actual is not null;

        if (actual is not null)
        {
            _esPorcentaje = actual.Tipo == TipoDescuentoEnum.Porcentaje;
            _textoValor = actual.Valor.ToString("0.##", CulturaArgentina);
        }
    }

    public string Titulo { get; }

    /// <summary>Hay un descuento que quitar: se ofrece "Quitar descuento".</summary>
    public bool TieneDescuentoActual { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsMonto))]
    [NotifyPropertyChangedFor(nameof(EtiquetaValor))]
    private bool _esPorcentaje = true;

    /// <summary>Opción complementaria de <see cref="EsPorcentaje"/>, para el segundo botón del selector.</summary>
    public bool EsMonto
    {
        get => !EsPorcentaje;
        set => EsPorcentaje = !value;
    }

    public string EtiquetaValor => EsPorcentaje ? "Porcentaje (%)" : "Importe ($)";

    [ObservableProperty]
    private string _textoValor = string.Empty;

    partial void OnEsPorcentajeChanged(bool value)
    {
        NotificarVistaPrevia();
    }

    partial void OnTextoValorChanged(string value)
    {
        NotificarVistaPrevia();
    }

    private decimal? Valor => decimal.TryParse(
        TextoValor,
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
        CulturaArgentina,
        out var valor)
        ? valor
        : null;

    /// <summary>Motivo por el que no se puede aplicar lo escrito; <c>null</c> si está vacío o es válido (DC-05, DC-06).</summary>
    public string? TextoError
    {
        get
        {
            if (string.IsNullOrWhiteSpace(TextoValor))
            {
                return null;
            }

            if (Valor is not { } valor || valor <= 0m)
            {
                return "Ingrese un valor mayor que cero.";
            }

            if (decimal.Round(valor, 2) != valor)
            {
                return "Se admiten hasta 2 decimales.";
            }

            if (EsPorcentaje)
            {
                return valor > DescuentoComercial.PorcentajeMaximo ? "El porcentaje no puede superar el 100 %." : null;
            }

            return valor > _importe
                ? $"No puede superar el importe ({Moneda(_importe)})."
                : null;
        }
    }

    public bool TieneError => TextoError is not null;

    /// <summary>El descuento que se aplicaría, o <c>null</c> si lo escrito no es válido.</summary>
    private DescuentoDto? Descuento => Valor is { } valor && !TieneError
        ? new DescuentoDto(EsPorcentaje ? TipoDescuentoEnum.Porcentaje : TipoDescuentoEnum.Monto, valor)
        : null;

    private decimal MontoDescontado => Descuento?.CalcularSobre(_importe) ?? 0m;

    public string ImporteTexto => Moneda(_importe);

    public string DescuentoTexto => $"-{Moneda(MontoDescontado)}";

    public string ResultadoTexto => Moneda(_importe - MontoDescontado);

    /// <summary>Lo decidido; <c>null</c> mientras no se aplicó ni se quitó (equivale a cancelar).</summary>
    public Services.ResultadoDescuento? Resultado { get; private set; }

    /// <summary>Lo levanta el ViewModel al aplicar o quitar, para que la vista cierre el diálogo.</summary>
    public event EventHandler? CierreSolicitado;

    private bool PuedeAplicar()
    {
        return Descuento is not null;
    }

    [RelayCommand(CanExecute = nameof(PuedeAplicar))]
    private void Aplicar()
    {
        if (Descuento is { } descuento)
        {
            Cerrar(new Services.ResultadoDescuento(descuento));
        }
    }

    [RelayCommand]
    private void Quitar()
    {
        Cerrar(new Services.ResultadoDescuento(null));
    }

    private void Cerrar(Services.ResultadoDescuento resultado)
    {
        Resultado = resultado;
        CierreSolicitado?.Invoke(this, EventArgs.Empty);
    }

    private void NotificarVistaPrevia()
    {
        OnPropertyChanged(nameof(TextoError));
        OnPropertyChanged(nameof(TieneError));
        OnPropertyChanged(nameof(DescuentoTexto));
        OnPropertyChanged(nameof(ResultadoTexto));
        AplicarCommand.NotifyCanExecuteChanged();
    }

    private static string Moneda(decimal importe)
    {
        return importe.ToString(importe == decimal.Truncate(importe) ? "C0" : "C2", CulturaArgentina);
    }
}
