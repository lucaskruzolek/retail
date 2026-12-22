using System.Windows;
using Retail.App.ViewModels.Comun;
using Wpf.Ui.Controls;

namespace Retail.App.Views.Dialogs;

/// <summary>
/// Diálogo de descuento de una línea o de la compra (RF-38). Se cierra al aplicar o quitar; Cancelar no deja resultado.
/// </summary>
public partial class DescuentoDialog : FluentWindow
{
    public DescuentoDialogViewModel ViewModel { get; }

    public DescuentoDialog(DescuentoDialogViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;

        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;

        InitializeComponent();

        ViewModel.CierreSolicitado += (_, _) => Close();

        Loaded += (_, _) =>
        {
            TxtValor.Focus();
            TxtValor.SelectAll();
        };
    }
}
