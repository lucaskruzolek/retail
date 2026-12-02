using System.Windows.Controls;
using Retail.App.ViewModels.Reportes;

namespace Retail.App.Views.Pages;

/// <summary>
/// Página Monotributo (IU-16). Solo conecta la vista con el ViewModel: la consulta, los estados especiales y la
/// exportación viven allí. La consulta corre en segundo plano al abrir la página.
/// </summary>
public partial class MonotributoView : UserControl
{
    public MonitorMonotributoViewModel ViewModel { get; }

    public MonotributoView(MonitorMonotributoViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        Loaded += async (_, _) => await ViewModel.CargarCommand.ExecuteAsync(null);
    }
}
