using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using FluentAssertions;
using Retail.App.Helpers;
using Xunit;

namespace Retail.App.UnitTests.Helpers;

public class SeleccionTextoHelperTests
{
    /// <summary>
    /// Aloja el control en una ventana real fuera de pantalla (el foco de teclado lo exige), ejecuta la prueba en el hilo
    /// STA compartido y cierra la ventana. <see cref="SeleccionTextoHelper.Registrar"/> es idempotente, así que llamarlo
    /// en cada prueba equivale a hacerlo una vez, como App.
    /// </summary>
    private static T EnVentana<TControl, T>(Func<TControl> crear, Func<TControl, T> prueba)
        where TControl : FrameworkElement
    {
        return WpfTestHelper.Run(() =>
        {
            SeleccionTextoHelper.Registrar();
            System.Windows.Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var contenido = crear();

            var ventana = new Window
            {
                Content = contenido,
                Width = 300,
                Height = 200,
                ShowInTaskbar = false,
                Left = -3000,
                Top = -3000
            };
            ventana.Show();
            ventana.UpdateLayout();

            try
            {
                return prueba(contenido);
            }
            finally
            {
                ventana.Close();
            }
        });
    }

    /// <summary>Deja procesar lo pendiente del Dispatcher (la reafirmación diferida de la selección).</summary>
    private static void ProcesarPendientes()
    {
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private static MouseButtonEventArgs ClicIzquierdo(UIElement origen)
    {
        return new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent,
            Source = origen
        };
    }

    public static TheoryData<string> TiposDeCuadro => new() { "TextBox", "ui:TextBox", "ui:NumberBox" };

    private static TextBox CrearCuadro(string tipo)
    {
        return tipo switch
        {
            "ui:TextBox" => new Wpf.Ui.Controls.TextBox { Text = "Cuaderno A4" },
            "ui:NumberBox" => new Wpf.Ui.Controls.NumberBox { Value = 1250 },
            _ => new TextBox { Text = "Cuaderno A4" }
        };
    }

    [Theory]
    [MemberData(nameof(TiposDeCuadro))]
    public void AlEnfocarConTeclado_ConTexto_SeleccionaTodoElContenido(string tipo)
    {
        var resultado = EnVentana(() => CrearCuadro(tipo), cuadro =>
        {
            cuadro.Focus();
            ProcesarPendientes();
            return (cuadro.SelectedText, cuadro.Text);
        });

        resultado.Text.Should().NotBeNullOrEmpty();
        resultado.SelectedText.Should().Be(resultado.Text);
    }

    [Theory]
    [MemberData(nameof(TiposDeCuadro))]
    public void ClicSobreCuadroSinFoco_EnfocaSeleccionaTodoYNoColocaElCursor(string tipo)
    {
        var (manejado, tieneFoco, seleccion, texto) = EnVentana(() => CrearCuadro(tipo), cuadro =>
        {
            var clic = ClicIzquierdo(cuadro);
            cuadro.RaiseEvent(clic);
            ProcesarPendientes();
            return (clic.Handled, cuadro.IsKeyboardFocused, cuadro.SelectedText, cuadro.Text);
        });

        manejado.Should().BeTrue("el primer clic solo enfoca: así el MouseDown no deshace la selección");
        tieneFoco.Should().BeTrue();
        seleccion.Should().Be(texto);
    }

    [Fact]
    public void ClicSobreCuadroConFoco_NoInterviene_ParaQueColoqueElCursor()
    {
        var manejado = EnVentana(() => new TextBox { Text = "Cuaderno A4" }, cuadro =>
        {
            cuadro.Focus();
            var clic = ClicIzquierdo(cuadro);
            cuadro.RaiseEvent(clic);
            return clic.Handled;
        });

        manejado.Should().BeFalse();
    }

    [Fact]
    public void AlEnfocar_ConCuadroVacio_NoFallaYNoSeleccionaNada()
    {
        var seleccionados = EnVentana(() => new TextBox(), cuadro =>
        {
            cuadro.Focus();
            return cuadro.SelectionLength;
        });

        seleccionados.Should().Be(0);
    }

    [Fact]
    public void AlEnfocar_ConCuadroDeSoloLectura_NoSelecciona()
    {
        var resultado = EnVentana(() => new TextBox { Text = "Solo lectura", IsReadOnly = true }, cuadro =>
        {
            var clic = ClicIzquierdo(cuadro);
            cuadro.RaiseEvent(clic);
            cuadro.Focus();
            return (clic.Handled, cuadro.SelectionLength);
        });

        resultado.Handled.Should().BeFalse();
        resultado.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void AlEnfocar_ConCuadroMultilinea_NoSelecciona()
    {
        var seleccionados = EnVentana(() => new TextBox { Text = "Línea 1\nLínea 2", AcceptsReturn = true }, cuadro =>
        {
            cuadro.Focus();
            return cuadro.SelectionLength;
        });

        seleccionados.Should().Be(0);
    }

    [Fact]
    public void AlEnfocar_ConCuadroDeContrasena_NoSelecciona()
    {
        var resultado = EnVentana(() => new Wpf.Ui.Controls.PasswordBox { Password = "secreto" }, cuadro =>
        {
            var clic = ClicIzquierdo(cuadro);
            cuadro.RaiseEvent(clic);
            cuadro.Focus();
            return (clic.Handled, cuadro.SelectionLength);
        });

        resultado.Handled.Should().BeFalse();
        resultado.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void AlEnfocar_ConSeleccionarAlEnfocarEnFalso_NoSelecciona()
    {
        var resultado = EnVentana(() =>
            {
                var c = new TextBox { Text = "Cuaderno A4" };
                SeleccionTextoHelper.SetSeleccionarAlEnfocar(c, false);
                return c;
            }, cuadro =>
        {
            var clic = ClicIzquierdo(cuadro);
            cuadro.RaiseEvent(clic);
            cuadro.Focus();
            return (clic.Handled, cuadro.SelectionLength);
        });

        resultado.Handled.Should().BeFalse();
        resultado.SelectionLength.Should().Be(0);
    }

    [Fact]
    public void ClicSobreUnBotonInternoDelCuadro_NoLoIntercepta()
    {
        // Un cuadro con un botón dentro de su plantilla, como el "limpiar" de ui:TextBox.
        var manejado = EnVentana(
            () =>
            {
                var plantilla = (ControlTemplate)XamlReader.Parse(
                    "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                    "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>" +
                    "<Grid><ScrollViewer x:Name='PART_ContentHost'/><Button x:Name='Limpiar' HorizontalAlignment='Right' Width='20'/></Grid>" +
                    "</ControlTemplate>");
                return new TextBox { Text = "Cuaderno A4", Template = plantilla };
            },
            cuadro =>
            {
                cuadro.ApplyTemplate();
                var boton = (Button)cuadro.Template.FindName("Limpiar", cuadro);
                var clic = ClicIzquierdo(boton);
                boton.RaiseEvent(clic);
                return clic.Handled;
            });

        manejado.Should().BeFalse();
    }

    [Fact]
    public void ComboBoxEditable_AlEnfocarSuCuadroInterno_SeleccionaTodo()
    {
        var resultado = EnVentana(() => new ComboBox { IsEditable = true, Text = "Escritura" }, combo =>
        {
            combo.ApplyTemplate();
            var interno = (TextBox)combo.Template.FindName("PART_EditableTextBox", combo);
            interno.Focus();
            ProcesarPendientes();
            return (interno.SelectedText, interno.Text);
        });

        resultado.Text.Should().Be("Escritura");
        resultado.SelectedText.Should().Be("Escritura");
    }

    [Fact]
    public void Registrar_LlamadoVariasVeces_NoDuplicaElComportamiento()
    {
        var manejado = EnVentana(() => new TextBox { Text = "Cuaderno A4" }, cuadro =>
        {
            SeleccionTextoHelper.Registrar();
            SeleccionTextoHelper.Registrar();

            // Con el manejador duplicado, el segundo vería el cuadro ya enfocado y no marcaría Handled; con uno solo sí.
            var clic = ClicIzquierdo(cuadro);
            cuadro.RaiseEvent(clic);
            return clic.Handled;
        });

        manejado.Should().BeTrue();
    }

    [Fact]
    public void CeldaDeGrillaEnEdicion_AlEscribirUnaLetraSobreLaCelda_ElPrimerCaracterNoQuedaSeleccionado()
    {
        // Riesgo conocido: al empezar a editar tipeando, DataGrid pone la letra en el cuadro y ubica el cursor al final.
        // Si el SelectAll posterior la dejara seleccionada, la letra siguiente la reemplazaría.
        var resultado = EnVentana(
            () =>
            {
                var grilla = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false };
                grilla.Columns.Add(new DataGridTextColumn { Header = "Cantidad", Binding = new System.Windows.Data.Binding(nameof(FilaDePrueba.Cantidad)) });
                grilla.ItemsSource = new List<FilaDePrueba> { new() { Cantidad = "12" } };
                return grilla;
            },
            grilla =>
            {
                grilla.UpdateLayout();
                grilla.CurrentCell = new DataGridCellInfo(grilla.Items[0], grilla.Columns[0]);
                grilla.BeginEdit(new TextCompositionEventArgs(
                    Keyboard.PrimaryDevice,
                    new TextComposition(InputManager.Current, grilla, "7"))
                {
                    RoutedEvent = UIElement.TextInputEvent
                });
                grilla.UpdateLayout();
                ProcesarPendientes();

                var cuadro = DescendientesDe<TextBox>(grilla).Single();
                return (cuadro.Text, cuadro.SelectionLength);
            });

        resultado.Text.Should().Be("7");
        resultado.SelectionLength.Should().Be(0);
    }

    private static IEnumerable<TElemento> DescendientesDe<TElemento>(DependencyObject raiz)
        where TElemento : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz); i++)
        {
            var hijo = System.Windows.Media.VisualTreeHelper.GetChild(raiz, i);
            if (hijo is TElemento buscado)
            {
                yield return buscado;
            }

            foreach (var nieto in DescendientesDe<TElemento>(hijo))
            {
                yield return nieto;
            }
        }
    }

    private sealed class FilaDePrueba
    {
        public string Cantidad { get; set; } = string.Empty;
    }
}
