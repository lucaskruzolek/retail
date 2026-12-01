using System.Windows.Controls;
using Retail.App.ViewModels.Fiscal;

namespace Retail.App.Views.Pages;

/// <summary>
/// Consola Fiscal (IU-07, solo Gerente). Solo conecta la grilla con el ViewModel: la lista, el reintento en lote y la
/// reimpresión viven allí.
/// </summary>
public partial class ConsolaFiscalView : UserControl
{
    public ConsolaFiscalViewModel ViewModel { get; }

    public ConsolaFiscalView(ConsolaFiscalViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        Loaded += async (_, _) =>
        {
            // La vista se recrea al volver a la página: solo consulta la primera vez
            if (ViewModel.Comprobantes.Count == 0 && !ViewModel.IsBusy)
            {
                await ViewModel.InicializarAsync();
            }
        };
    }
}
