using System.Windows;
using System.Windows.Controls;
using MahApps.Metro.IconPacks;

namespace Retail.App.Views.Components;

/// <summary>
/// Sección plegable de una página de configuración: ícono, título (<see cref="HeaderedContentControl.Header"/>), una línea que
/// dice qué se ajusta adentro y, si algo pide atención, un aviso que se ve aun con la sección cerrada. Su plantilla vive en
/// <c>Styles/Controls.xaml</c>.
/// </summary>
public class SeccionDesplegable : Expander
{
    public static readonly DependencyProperty IconoProperty =
        DependencyProperty.Register(nameof(Icono), typeof(PackIconBoxIconsKind), typeof(SeccionDesplegable), new PropertyMetadata(PackIconBoxIconsKind.None));

    public static readonly DependencyProperty ResumenProperty =
        DependencyProperty.Register(nameof(Resumen), typeof(string), typeof(SeccionDesplegable), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty AvisoProperty =
        DependencyProperty.Register(nameof(Aviso), typeof(string), typeof(SeccionDesplegable), new PropertyMetadata(null));

    static SeccionDesplegable()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(SeccionDesplegable), new FrameworkPropertyMetadata(typeof(SeccionDesplegable)));
    }

    public PackIconBoxIconsKind Icono
    {
        get => (PackIconBoxIconsKind)GetValue(IconoProperty);
        set => SetValue(IconoProperty, value);
    }

    public string Resumen
    {
        get => (string)GetValue(ResumenProperty);
        set => SetValue(ResumenProperty, value);
    }

    /// <summary>Texto corto de atención ("Facturación inactiva"). Nulo: no se muestra.</summary>
    public string? Aviso
    {
        get => (string?)GetValue(AvisoProperty);
        set => SetValue(AvisoProperty, value);
    }
}
