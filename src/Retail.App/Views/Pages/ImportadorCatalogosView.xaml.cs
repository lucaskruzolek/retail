using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Retail.App.Helpers;
using Retail.App.ViewModels.Proveedores;
using Retail.Application.DTOs.Proveedores;

namespace Retail.App.Views.Pages;

/// <summary>
/// Code-behind de la vista del Catálogo de Proveedores e Importación Masiva (Etapa 2.2).
/// Conecta el ViewModel por inyección de dependencias, evita que el clic en una fila la seleccione (la selección es por
/// casilla, enlazada al ViewModel) y conecta los atajos de teclado.
/// </summary>
public partial class ImportadorCatalogosView : UserControl
{
    public ImportadorCatalogosViewModel ViewModel { get; }

    public ImportadorCatalogosView(ImportadorCatalogosViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        Loaded += async (s, e) =>
        {
            if (ViewModel.ProveedoresDisponibles.Count == 0)
            {
                await ViewModel.CargarProveedoresDisponiblesAsync();
            }
        };

        foreach (var binding in InputBindings.OfType<System.Windows.Input.KeyBinding>())
        {
            if (binding.Key == System.Windows.Input.Key.F9)
            {
                binding.Command = ViewModel.ImportarPlanillaCommand;
            }
        }
    }

    /// <summary>
    /// Doble clic en una fila abre la edición de ese ítem, igual que en Artículos: se engancha a la fila (el encabezado y
    /// el área vacía no lo disparan) y se ignora sobre la casilla y los botones de la fila.
    /// </summary>
    private void Fila_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left
            || sender is not DataGridRow fila
            || fila.Item is not CatalogoProveedorDto item
            || FilaDeGrillaHelper.EsClicSobreUnBoton(e.OriginalSource as DependencyObject, fila))
        {
            return;
        }

        if (ViewModel.EditarItemCatalogoCommand.CanExecute(item))
        {
            ViewModel.EditarItemCatalogoCommand.Execute(item);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Evita que el clic en una fila del DataGrid la seleccione, a menos que el clic se origine en el CheckBox o en un botón de acción.
    /// </summary>
    private void DataGridRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep)
        {
            var isCheckBox = FindVisualParent<CheckBox>(dep) != null;
            var isButton = FindVisualParent<Button>(dep) != null;

            if (!isCheckBox && !isButton)
            {
                e.Handled = true;
            }
        }
    }

    private static T? FindVisualParent<T>(DependencyObject child) where T : DependencyObject
    {
        var parentObject = VisualTreeHelper.GetParent(child);
        if (parentObject is null)
        {
            return null;
        }

        return parentObject is T parent ? parent : FindVisualParent<T>(parentObject);
    }
}
