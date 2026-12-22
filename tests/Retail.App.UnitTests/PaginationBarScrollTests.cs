using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FluentAssertions;
using Retail.App.UnitTests.Helpers;
using Retail.App.Views.Components;
using Xunit;

namespace Retail.App.UnitTests;

/// <summary>Al cambiar de página, la grilla que acompaña a <see cref="PaginationBar"/> vuelve a la primera fila.</summary>
public class PaginationBarScrollTests
{
    [Fact]
    public void PaginaActual_AlCambiar_SubeLaGrillaALaPrimeraFila()
    {
        WpfTestHelper.Run(() =>
        {
            // Cerrar la última ventana apagaría la Application compartida de la suite
            System.Windows.Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var grilla = new DataGrid { ItemsSource = Enumerable.Range(1, 100).Select(n => new { Numero = n }).ToList() };
            var barra = new PaginationBar();
            var contenedor = new DockPanel();
            DockPanel.SetDock(barra, Dock.Bottom);
            contenedor.Children.Add(barra);
            contenedor.Children.Add(grilla);
            var ventana = new Window
            {
                Content = contenedor,
                Left = -10000,
                Top = -10000,
                Width = 800,
                Height = 300,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None
            };
            ventana.Show();
            ventana.UpdateLayout();

            try
            {
                var scroll = BuscarScroll(grilla)!;
                scroll.ScrollToBottom();
                ventana.UpdateLayout();
                scroll.VerticalOffset.Should().BeGreaterThan(0);

                barra.PaginaActual = 2;
                ventana.UpdateLayout();

                scroll.VerticalOffset.Should().Be(0);
            }
            finally
            {
                ventana.Close();
            }
        });
    }

    private static ScrollViewer? BuscarScroll(DependencyObject raiz)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var hijo = VisualTreeHelper.GetChild(raiz, i);
            if ((hijo as ScrollViewer ?? BuscarScroll(hijo)) is { } encontrado)
            {
                return encontrado;
            }
        }

        return null;
    }
}
