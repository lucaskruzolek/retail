using System.Windows;
using Retail.App.Views.Components;

namespace Retail.App.UnitTests.Helpers;

/// <summary>
/// El contenido de una sección plegada no se mide ni se dibuja: las pruebas de Ajustes las abren para resolver sus recursos
/// y capturarlas.
/// </summary>
public static class SeccionesAjustes
{
    public static T AbrirTodas<T>(T vista)
        where T : DependencyObject
    {
        Abrir(vista);
        return vista;
    }

    private static void Abrir(DependencyObject nodo)
    {
        if (nodo is SeccionDesplegable seccion)
        {
            seccion.IsExpanded = true;
        }

        foreach (var hijo in LogicalTreeHelper.GetChildren(nodo).OfType<DependencyObject>())
        {
            Abrir(hijo);
        }
    }
}
