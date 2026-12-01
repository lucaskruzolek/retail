using System.Windows.Controls;
using Retail.App.ViewModels.Ventas;

namespace Retail.App.Views.Pages;

/// <summary>
/// Pantalla Ventas (IU-15). Solo conecta la grilla con el ViewModel: la consulta, los filtros y las acciones de cada fila
/// viven allí.
/// </summary>
public partial class VentasView : UserControl
{
    public VentasViewModel ViewModel { get; }

    public VentasView(VentasViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        Loaded += async (_, _) =>
        {
            // La vista se recrea al volver a la página: solo consulta la primera vez
            if (ViewModel.Ventas.Count == 0 && !ViewModel.IsBusy)
            {
                await ViewModel.InicializarAsync();
            }
        };
    }
}
