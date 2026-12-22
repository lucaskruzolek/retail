using System.Diagnostics;

namespace Retail.App.Services;

/// <summary>
/// Reinicio real: lanza el mismo ejecutable y apaga la aplicación WPF actual.
/// </summary>
public class ReinicioAplicacion : IReinicioAplicacion
{
    /// <summary>
    /// Argumento de la copia nueva: le dice que espere a que esta termine de cerrar su sesión, en lugar de tomarla por una
    /// segunda copia abierta por error.
    /// </summary>
    public const string Argumento = "--reinicio";

    public void Reiniciar()
    {
        var rutaEjecutable = Environment.ProcessPath
            ?? throw new InvalidOperationException("No se pudo determinar el ejecutable de la aplicación.");

        // La nueva instancia arranca antes de cerrar esta: si no pudiera iniciarse, la actual sigue abierta.
        Process.Start(new ProcessStartInfo(rutaEjecutable, Argumento) { UseShellExecute = true });

        CierreAplicacion.Solicitar();
    }
}
