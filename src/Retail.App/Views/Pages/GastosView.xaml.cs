using System.Windows.Controls;
using Retail.App.ViewModels.Gastos;

namespace Retail.App.Views.Pages;

/// <summary>
/// Code-behind de la lista de gastos del negocio. Recibe <see cref="GastosViewModel"/> por inyección de dependencias,
/// enlaza los atajos de teclado e inicia la carga asíncrona.
/// </summary>
public partial class GastosView : UserControl
{
    public GastosViewModel ViewModel { get; }

    public GastosView(GastosViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        // Los KeyBinding no heredan el DataContext: los comandos se enlazan acá.
        foreach (var binding in InputBindings.OfType<System.Windows.Input.KeyBinding>())
        {
            binding.Command = binding.Key switch
            {
                System.Windows.Input.Key.F2 => ViewModel.NuevoCommand,
                System.Windows.Input.Key.F4 => ViewModel.EditarCommand,
                System.Windows.Input.Key.F5 => ViewModel.CargarCommand,
                _ => binding.Command
            };
        }

        Loaded += async (_, _) =>
        {
            if (ViewModel.Gastos.Count == 0)
            {
                await ViewModel.CargarCommand.ExecuteAsync(null);
            }
        };
    }
}
