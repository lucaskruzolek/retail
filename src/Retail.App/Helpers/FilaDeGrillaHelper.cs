using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Retail.App.Helpers;

/// <summary>
/// Apoyo para los gestos sobre filas de una grilla.
/// </summary>
public static class FilaDeGrillaHelper
{
    /// <summary>
    /// Indica si el clic cayó sobre un botón o una casilla de la fila, que ya hacen lo suyo. Sube por el árbol visual
    /// desde el origen hasta la fila; los elementos que no son visuales (el texto de un Run) se resuelven por su padre
    /// lógico.
    /// </summary>
    public static bool EsClicSobreUnBoton(DependencyObject? origen, DataGridRow fila)
    {
        var actual = origen;
        while (actual is not null && !ReferenceEquals(actual, fila))
        {
            if (actual is ButtonBase)
            {
                return true;
            }

            actual = actual is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(actual)
                : LogicalTreeHelper.GetParent(actual);
        }

        return false;
    }
}
