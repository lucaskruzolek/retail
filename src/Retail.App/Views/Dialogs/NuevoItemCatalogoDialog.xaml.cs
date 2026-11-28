using System.Windows;
using Wpf.Ui.Controls;

namespace Retail.App.Views.Dialogs;

/// <summary>
/// Code-behind del diálogo modal para cargar a mano un ítem en el catálogo de un proveedor.
/// </summary>
public partial class NuevoItemCatalogoDialog : FluentWindow
{
    public NuevoItemCatalogoDialog()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
    }
}
