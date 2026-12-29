using System.Windows;
using Retail.App.ViewModels.Clientes;

namespace Retail.App.Views.Dialogs;

public partial class LiquidarCuentaDialog : Wpf.Ui.Controls.FluentWindow
{
    public LiquidarCuentaViewModel ViewModel { get; }

    public LiquidarCuentaDialog(LiquidarCuentaViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;

        ViewModel.RequestClose += (_, resultado) =>
        {
            DialogResult = resultado;
            Close();
        };

        Loaded += async (_, _) => await ViewModel.InicializarAsync();

        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
    }
}
