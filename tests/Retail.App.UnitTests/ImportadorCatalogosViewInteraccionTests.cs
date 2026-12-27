using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Pedidos;
using Retail.App.ViewModels.Proveedores;
using Retail.App.Views.Pages;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Xunit;

namespace Retail.App.UnitTests;

/// <summary>
/// Doble clic real en la grilla del catálogo. La vista marca como manejado el clic para que la fila no se seleccione,
/// así que se reproduce la cadena completa del clic y no solo el evento de doble clic.
/// </summary>
public class ImportadorCatalogosViewInteraccionTests
{
    private sealed record Escenario(IProveedorDialogService Dialogos, ImportadorCatalogosView Vista);

    private static Escenario Crear()
    {
        var dialogos = Substitute.For<IProveedorDialogService>();
        var viewModel = new ImportadorCatalogosViewModel(
            Substitute.For<IProveedorService>(),
            dialogos,
            Substitute.For<IInventarioService>(),
            Substitute.For<IRubroService>(),
            Substitute.For<IClasificacionCatalogoService>(),
            Substitute.For<INavigationService>(),
            new IncorporarArticulosModalViewModel(
                Substitute.For<IClasificacionService>(),
                Substitute.For<ITerminoClasificacionService>(),
                Substitute.For<IEquivalenciaClasificacionService>(),
                Substitute.For<IRubroService>(),
                Substitute.For<ICurrentUserSession>(),
                NullLogger<IncorporarArticulosModalViewModel>.Instance),
            new FlujoPedirArticulos(
                Substitute.For<IPedidoService>(),
                Substitute.For<IPedidoDialogService>(),
                Substitute.For<ICurrentUserSession>(),
                NullLogger<FlujoPedirArticulos>.Instance),
            TimeProvider.System,
            NullLogger<ImportadorCatalogosViewModel>.Instance);

        viewModel.ItemsCatalogo.Add(Item(1, "Cuaderno A4"));
        viewModel.ItemsCatalogo.Add(Item(2, "Lapicera Azul"));

        var vista = new ImportadorCatalogosView(viewModel);
        vista.Measure(new Size(1400, 800));
        vista.Arrange(new Rect(0, 0, 1400, 800));
        vista.UpdateLayout();
        return new Escenario(dialogos, vista);
    }

    private static CatalogoProveedorDto Item(int id, string descripcion)
    {
        return new CatalogoProveedorDto
        {
            Id = id,
            IdProveedor = 1,
            CodigoProveedor = $"COD-{id}",
            DescripcionProveedor = descripcion,
            CostoReposicion = 100m
        };
    }

    /// <summary>
    /// Lo que hace WPF con el segundo clic: baja el Preview y solo si nadie lo marcó como atendido sube el MouseDown
    /// (<c>MouseDevice.PostProcessInput</c>).
    /// </summary>
    private static void SegundoClic(UIElement origen)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left);
        typeof(MouseButtonEventArgs)
            .GetProperty(nameof(MouseButtonEventArgs.ClickCount))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(args, [2]);

        args.RoutedEvent = Mouse.PreviewMouseDownEvent;
        origen.RaiseEvent(args);
        if (!args.Handled)
        {
            args.RoutedEvent = Mouse.MouseDownEvent;
            origen.RaiseEvent(args);
        }
    }

    private static int Ediciones(Escenario e, int id)
    {
        return e.Dialogos.ReceivedCalls().Count(c =>
            c.GetMethodInfo().Name == nameof(IProveedorDialogService.AbrirEditarItemCatalogoAsync)
            && ((CatalogoProveedorDto)c.GetArguments()[0]!).Id == id);
    }

    private static DataGridRow Fila(Escenario e, int id)
    {
        return Descendientes<DataGridRow>(e.Vista).Single(f => (f.Item as CatalogoProveedorDto)?.Id == id);
    }

    [Fact]
    public void DobleClic_SobreElTextoDeUnaFila_AbreLaEdicionDeEsaFila()
    {
        int segunda = 0;
        int primera = 0;

        WpfTestHelper.Run(() =>
        {
            var e = Crear();
            var texto = Descendientes<TextBlock>(Fila(e, 2)).First(t => t.Text == "Lapicera Azul");

            SegundoClic(texto);

            segunda = Ediciones(e, 2);
            primera = Ediciones(e, 1);
        });

        segunda.Should().Be(1);
        primera.Should().Be(0);
    }

    [Fact]
    public void DobleClic_SobreLaCasillaOUnBotonDeLaFila_NoAbreLaEdicion()
    {
        int ediciones = 0;

        WpfTestHelper.Run(() =>
        {
            var e = Crear();
            var fila = Fila(e, 2);

            SegundoClic(Descendientes<CheckBox>(fila).First());
            SegundoClic(Descendientes<Button>(fila).First(b => b.IsVisible || b.Visibility == Visibility.Visible));

            ediciones = Ediciones(e, 2);
        });

        ediciones.Should().Be(0);
    }

    private static IEnumerable<T> Descendientes<T>(DependencyObject raiz) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var hijo = VisualTreeHelper.GetChild(raiz, i);
            if (hijo is T encontrado)
            {
                yield return encontrado;
            }

            foreach (var nieto in Descendientes<T>(hijo))
            {
                yield return nieto;
            }
        }
    }
}
