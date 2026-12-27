using System.ComponentModel;
using Retail.App.ViewModels.Sistema;
using Wpf.Ui.Controls;

namespace Retail.App.Views.Dialogs;

/// <summary>
/// Ventana chica, que se puede minimizar y muestra el cierre de Retail, la cuenta regresiva y el avance de la actualización.
/// </summary>
public partial class ProgresoSistemaWindow : FluentWindow
{
    private readonly ProgresoSistemaViewModel _viewModel;

    public ProgresoSistemaWindow(ProgresoSistemaViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = !_viewModel.PuedeCerrarse;
        base.OnClosing(e);
    }
}
