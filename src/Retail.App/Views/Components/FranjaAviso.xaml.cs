using System.Windows;
using System.Windows.Controls;
using MahApps.Metro.IconPacks;
using Retail.App.ViewModels.Comun;

namespace Retail.App.Views.Components;

/// <summary>
/// Franja de aviso dentro de la página (no flotante): un mensaje que el usuario debe ver sin pasar el mouse, con el
/// semáforo de <see cref="Severidad"/> y, si hay, una acción a la derecha (<see cref="Accion"/>).
/// </summary>
public partial class FranjaAviso : UserControl
{
    public static readonly DependencyProperty SeveridadProperty =
        DependencyProperty.Register(
            nameof(Severidad),
            typeof(SeveridadAvisoEnum),
            typeof(FranjaAviso),
            new PropertyMetadata(SeveridadAvisoEnum.Informacion, (d, _) => ((FranjaAviso)d).Aplicar()));

    public static readonly DependencyProperty TextoProperty =
        DependencyProperty.Register(
            nameof(Texto),
            typeof(string),
            typeof(FranjaAviso),
            new PropertyMetadata(string.Empty, (d, _) => ((FranjaAviso)d).Aplicar()));

    public static readonly DependencyProperty AccionProperty =
        DependencyProperty.Register(
            nameof(Accion),
            typeof(object),
            typeof(FranjaAviso),
            new PropertyMetadata(null, (d, e) => ((FranjaAviso)d).PresentadorAccion.Content = e.NewValue));

    public FranjaAviso()
    {
        InitializeComponent();
        Aplicar();
    }

    public SeveridadAvisoEnum Severidad
    {
        get => (SeveridadAvisoEnum)GetValue(SeveridadProperty);
        set => SetValue(SeveridadProperty, value);
    }

    public string Texto
    {
        get => (string)GetValue(TextoProperty);
        set => SetValue(TextoProperty, value);
    }

    /// <summary>Contenido de la derecha de la franja (un botón), o <c>null</c>.</summary>
    public object? Accion
    {
        get => GetValue(AccionProperty);
        set => SetValue(AccionProperty, value);
    }

    private void Aplicar()
    {
        if (Franja is null)
        {
            return;
        }

        var (fondo, borde, texto, icono) = Severidad switch
        {
            SeveridadAvisoEnum.Exito => ("SuccessBackgroundBrush", "SuccessBorderBrush", "SuccessForegroundBrush", PackIconBoxIconsKind.RegularCheckCircle),
            SeveridadAvisoEnum.Advertencia => ("WarningBackgroundBrush", "WarningBorderBrush", "WarningForegroundBrush", PackIconBoxIconsKind.RegularAlertTriangle),
            SeveridadAvisoEnum.Peligro => ("DangerBackgroundBrush", "DangerBorderBrush", "DangerForegroundBrush", PackIconBoxIconsKind.RegularXCircle),
            _ => ("SurfaceCardBrush", "SurfaceBorderBrush", "TextPrimaryBrush", PackIconBoxIconsKind.RegularInfoCircle)
        };

        Franja.SetResourceReference(Border.BackgroundProperty, fondo);
        Franja.SetResourceReference(Border.BorderBrushProperty, borde);
        Mensaje.SetResourceReference(TextBlock.ForegroundProperty, texto);
        Icono.SetResourceReference(Control.ForegroundProperty, texto);
        Icono.Kind = icono;
        Mensaje.Text = Texto;
    }
}
