using System.Windows.Input;
using Wpf.Ui.Controls;

namespace Retail.App.Views.Dialogs;

/// <summary>
/// Code-behind para el diálogo modal de incorporación de artículos del catálogo mayorista a la tienda.
/// </summary>
public partial class IncorporarArticulosModalDialog : FluentWindow
{
    public IncorporarArticulosModalDialog()
    {
        InitializeComponent();
    }

    // El lector de códigos termina cada lectura con Enter: sin esto, escanear accionaría "Confirmar" (botón por defecto).
    private void CodigoBarrasNuevo_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
        }
    }
}
