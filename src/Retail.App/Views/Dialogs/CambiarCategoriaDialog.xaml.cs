using System.Windows;
using Retail.App.ViewModels.Articulos;
using Wpf.Ui.Controls;

namespace Retail.App.Views.Dialogs;

/// <summary>
/// Diálogo para cambiar el rubro o la categoría de un grupo de artículos (RF-04). Cancelar no deja resultado.
/// </summary>
public partial class CambiarCategoriaDialog : FluentWindow
{
    public CambiarCategoriaViewModel ViewModel { get; }

    public CambiarCategoriaDialog(CambiarCategoriaViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;

        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;

        InitializeComponent();

        ViewModel.CierreSolicitado += (_, _) => Close();

        Loaded += (_, _) => (ViewModel.RubroSeleccionado is null ? CmbRubro : CmbCategoria).Focus();
    }
}
