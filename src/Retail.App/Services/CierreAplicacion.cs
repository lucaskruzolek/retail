namespace Retail.App.Services;

/// <summary>
/// Pide salir de la aplicación. Cierra la ventana principal, igual que la ✕, para que el usuario vea el progreso del cierre;
/// sin ventana principal termina directamente y <c>App.OnExit</c> cierra la sesión.
/// </summary>
public static class CierreAplicacion
{
    public static void Solicitar()
    {
        var aplicacion = System.Windows.Application.Current;
        if (aplicacion.MainWindow is MainWindow { IsVisible: true } principal)
        {
            principal.Close();
            return;
        }

        aplicacion.Shutdown();
    }
}
