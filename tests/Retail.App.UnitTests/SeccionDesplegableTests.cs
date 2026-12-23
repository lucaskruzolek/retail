using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FluentAssertions;
using Retail.App.UnitTests.Helpers;
using Retail.App.Views.Components;
using Xunit;

namespace Retail.App.UnitTests;

/// <summary>
/// La cabecera de una sección desplegable ocupa todo su ancho: la flecha queda a la derecha, alineada entre secciones, y toda
/// la fila responde al clic, sin importar el largo del texto.
/// </summary>
public class SeccionDesplegableTests
{
    [Theory]
    [InlineData("Cobro", "Corto", null)]
    [InlineData("Escala de categorías del monotributo", "Topes de ingresos de cada categoría publicados por ARCA", "Revisar")]
    public void Cabecera_ConCualquierLargoDeTexto_OcupaTodoElAncho(string titulo, string resumen, string? aviso)
    {
        double anchoCabecera = 0;

        WpfTestHelper.Run(() =>
        {
            var seccion = new SeccionDesplegable { Header = titulo, Resumen = resumen, Aviso = aviso, Content = new TextBlock() };
            var contenedor = new Grid { Width = 720 };
            contenedor.Children.Add(seccion);
            contenedor.Measure(new Size(720, 400));
            contenedor.Arrange(new Rect(0, 0, 720, 400));
            contenedor.UpdateLayout();

            anchoCabecera = ((ToggleButton)seccion.Template.FindName("Cabecera", seccion)).ActualWidth;
        });

        anchoCabecera.Should().Be(720);
    }
}
