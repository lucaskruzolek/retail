using System.Collections;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Retail.App.Views.Components;

/// <summary>
/// Anfitrión de los avisos flotantes: dibuja la lista <see cref="Avisos"/> como tarjetas apiladas, abajo y al centro del
/// espacio que se le da. No conoce al servicio: recibe la colección y el comando de la ✕ por enlace, así el shell lo conecta
/// a <c>IAvisoFlotanteService</c> y la galería de estilos lo alimenta con datos de muestra.
/// </summary>
public partial class AvisosFlotantesHost : UserControl
{
    public static readonly DependencyProperty AvisosProperty = DependencyProperty.Register(
        nameof(Avisos),
        typeof(IEnumerable),
        typeof(AvisosFlotantesHost),
        new PropertyMetadata(null));

    public static readonly DependencyProperty CerrarComandoProperty = DependencyProperty.Register(
        nameof(CerrarComando),
        typeof(ICommand),
        typeof(AvisosFlotantesHost),
        new PropertyMetadata(null));

    public AvisosFlotantesHost()
    {
        InitializeComponent();
    }

    /// <summary>Avisos a mostrar (<c>AvisoFlotante</c>), del más viejo al más nuevo; el más nuevo queda abajo.</summary>
    public IEnumerable? Avisos
    {
        get => (IEnumerable?)GetValue(AvisosProperty);
        set => SetValue(AvisosProperty, value);
    }

    /// <summary>Comando de la ✕ de cada tarjeta; recibe el aviso como parámetro.</summary>
    public ICommand? CerrarComando
    {
        get => (ICommand?)GetValue(CerrarComandoProperty);
        set => SetValue(CerrarComandoProperty, value);
    }
}
