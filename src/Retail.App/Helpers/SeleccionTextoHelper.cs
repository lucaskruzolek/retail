using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Retail.App.Helpers;

/// <summary>
/// Al entrar a un cuadro de texto (con el teclado o con un clic) se selecciona todo su contenido, para que lo que se
/// tipee lo reemplace. Se registra UNA vez como manejador de clase de <see cref="TextBox"/> (<see cref="Registrar"/>),
/// así alcanza a todos los cuadros de la aplicación: <c>ui:TextBox</c>, <c>ui:NumberBox</c>, el cuadro interno de un
/// <c>ComboBox</c> editable, las celdas editables de una grilla y los componentes con plantilla propia, sin tocar
/// ningún XAML.
/// <para>
/// El clic necesita un tratamiento aparte: si el foco llegara en <c>MouseDown</c>, el mismo clic colocaría el cursor y
/// desharía la selección. Por eso el primer clic sobre un cuadro sin foco solo lo enfoca (queda todo seleccionado); los
/// clics siguientes colocan el cursor con normalidad.
/// </para>
/// <para>
/// No interviene en cuadros de solo lectura, de contraseña ni multilínea, ni en los que declaran
/// <see cref="SeleccionarAlEnfocarProperty"/> en <c>False</c>.
/// </para>
/// </summary>
public static class SeleccionTextoHelper
{
    /// <summary>Permite excluir un cuadro puntual: <c>helpers:SeleccionTextoHelper.SeleccionarAlEnfocar="False"</c>.</summary>
    public static readonly DependencyProperty SeleccionarAlEnfocarProperty =
        DependencyProperty.RegisterAttached(
            "SeleccionarAlEnfocar",
            typeof(bool),
            typeof(SeleccionTextoHelper),
            new PropertyMetadata(true));

    private static readonly object s_candado = new();
    private static bool s_registrado;

    public static bool GetSeleccionarAlEnfocar(DependencyObject objeto)
    {
        return (bool)objeto.GetValue(SeleccionarAlEnfocarProperty);
    }

    public static void SetSeleccionarAlEnfocar(DependencyObject objeto, bool valor)
    {
        objeto.SetValue(SeleccionarAlEnfocarProperty, valor);
    }

    /// <summary>
    /// Conecta el comportamiento a todos los <see cref="TextBox"/> de la aplicación. Es idempotente: los manejadores de
    /// clase viven en todo el <c>AppDomain</c> y registrarlos dos veces los ejecutaría dos veces.
    /// </summary>
    public static void Registrar()
    {
        lock (s_candado)
        {
            if (s_registrado)
            {
                return;
            }

            s_registrado = true;
        }

        EventManager.RegisterClassHandler(
            typeof(TextBox),
            UIElement.PreviewMouseLeftButtonDownEvent,
            new MouseButtonEventHandler(AlPresionarConElMouse));

        EventManager.RegisterClassHandler(
            typeof(TextBox),
            UIElement.GotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler(AlRecibirElFoco));
    }

    /// <summary>
    /// Regla pura: ¿corresponde seleccionar todo al entrar a este cuadro?
    /// </summary>
    internal static bool DebeSeleccionar(TextBox cuadro)
    {
        return GetSeleccionarAlEnfocar(cuadro)
            && !cuadro.IsReadOnly
            && !cuadro.AcceptsReturn
            && cuadro is not Wpf.Ui.Controls.PasswordBox;
    }

    private static void AlPresionarConElMouse(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox cuadro
            || cuadro.IsKeyboardFocusWithin
            || !DebeSeleccionar(cuadro)
            || VieneDeUnBoton(e.OriginalSource, cuadro))
        {
            return;
        }

        // El clic solo enfoca: GotKeyboardFocus selecciona todo y, al no procesarse el MouseDown, nada lo deshace.
        cuadro.Focus();
        e.Handled = true;
    }

    private static void AlRecibirElFoco(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not TextBox cuadro || !DebeSeleccionar(cuadro))
        {
            return;
        }

        cuadro.SelectAll();

        // ui:TextBox reubica el cursor al final al ganar el foco, después de este manejador. Se reafirma la selección
        // cuando termina de procesarse el cambio de foco, solo si el texto sigue igual y la selección se perdió: si el
        // usuario ya escribió (o la grilla puso la primera letra de una edición), no se vuelve a seleccionar.
        var textoAlEntrar = cuadro.Text;
        cuadro.Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            () =>
            {
                if (cuadro.IsKeyboardFocused && cuadro.Text == textoAlEntrar && cuadro.SelectionLength == 0 && textoAlEntrar.Length > 0)
                {
                    cuadro.SelectAll();
                }
            });
    }

    /// <summary>
    /// Un botón dentro del cuadro (el "limpiar" de <c>ui:TextBox</c>, por ejemplo) debe recibir su clic: no se intercepta.
    /// </summary>
    private static bool VieneDeUnBoton(object origen, TextBox cuadro)
    {
        var actual = origen as DependencyObject;

        while (actual is not null && !ReferenceEquals(actual, cuadro))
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
