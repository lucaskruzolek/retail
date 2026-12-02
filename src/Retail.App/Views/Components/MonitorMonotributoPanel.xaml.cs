using System.Windows.Controls;

namespace Retail.App.Views.Components;

/// <summary>
/// Panel del monitor del monotributo (IU-16): el contenido de la opción "Monotributo" del selector de reportes del Tablero
/// (MM-25). No tiene encabezado ni exportación propios, son los del Tablero. Su DataContext es el
/// <c>MonitorMonotributoViewModel</c>, que el <c>DashboardViewModel</c> expone como <c>Monotributo</c> y carga al
/// seleccionar la opción.
/// </summary>
public partial class MonitorMonotributoPanel : UserControl
{
    public MonitorMonotributoPanel()
    {
        InitializeComponent();
    }
}
