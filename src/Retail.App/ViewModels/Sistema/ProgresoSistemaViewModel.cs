using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Retail.App.ViewModels.Sistema;

/// <summary>
/// Contenido de la ventana de progreso del sistema: cierre de Retail, cuenta regresiva y actualización. Una sola ventana
/// que cambia de texto, para que el usuario vea una secuencia y no varias ventanas.
/// </summary>
public partial class ProgresoSistemaViewModel : ObservableObject
{
    private Action? _accion;

    [ObservableProperty]
    private string _titulo = string.Empty;

    [ObservableProperty]
    private string _detalle = string.Empty;

    /// <summary>Muestra el círculo de progreso.</summary>
    [ObservableProperty]
    private bool _trabajando;

    /// <summary>Avance de 0 a 100; <c>null</c> mientras no se puede medir.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPorcentaje))]
    [NotifyPropertyChangedFor(nameof(TienePorcentaje))]
    private int? _porcentaje;

    public bool TienePorcentaje => Porcentaje is not null;

    public string? TextoPorcentaje => Porcentaje is { } porcentaje ? $"{porcentaje} %" : null;

    /// <summary>
    /// Queda por encima de las demás ventanas. Solo la cuenta regresiva: mientras actualiza, la PC se puede seguir usando.
    /// </summary>
    [ObservableProperty]
    private bool _siempreVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneAccion))]
    private string? _textoAccion;

    public bool TieneAccion => TextoAccion is not null;

    /// <summary>El usuario puede cerrar la ventana (Alt+F4): nunca mientras se guarda la sesión.</summary>
    public bool PuedeCerrarse { get; private set; }

    public void Mostrar(
        string titulo,
        string detalle,
        bool trabajando = true,
        string? textoAccion = null,
        Action? accion = null,
        bool puedeCerrarse = false,
        bool siempreVisible = false)
    {
        _accion = accion;
        PuedeCerrarse = puedeCerrarse;
        Titulo = titulo;
        Detalle = detalle;
        Trabajando = trabajando;
        TextoAccion = textoAccion;
        Porcentaje = null;
        SiempreVisible = siempreVisible;
    }

    [RelayCommand]
    private void EjecutarAccion() => _accion?.Invoke();
}
