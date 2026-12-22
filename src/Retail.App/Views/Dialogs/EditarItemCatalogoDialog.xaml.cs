using System.Windows;
using Wpf.Ui.Controls;

namespace Retail.App.Views.Dialogs;

/// <summary>
/// Code-behind del diálogo modal para corregir un ítem del catálogo de un proveedor.
/// </summary>
public partial class EditarItemCatalogoDialog : FluentWindow
{
    public EditarItemCatalogoDialog()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        MaxWidth = SystemParameters.WorkArea.Width;
    }
}
