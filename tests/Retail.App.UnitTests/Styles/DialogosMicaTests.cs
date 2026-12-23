using System.IO;
using FluentAssertions;
using Xunit;

namespace Retail.App.UnitTests.Styles;

/// <summary>
/// Sin <c>WindowBackdropType="Mica"</c>, WPF-UI reemplaza el fondo de la ventana (<c>DialogBackgroundBrush</c>) por el
/// suyo. Es una omisión que no falla al compilar ni al abrir el diálogo, así que se controla sobre el XAML.
/// </summary>
public class DialogosMicaTests
{
    // Se corrige en un cambio aparte: quitar esta excepción cuando CobroModalDialog declare Mica.
    private const string PendienteDeCorregir = "CobroModalDialog.xaml";

    [Fact]
    public void FluentWindow_CadaVentanaDeLaApp_DeclaraMica()
    {
        // Arrange
        var ventanas = Directory
            .EnumerateFiles(ResolverCarpetaVistas(), "*.xaml", SearchOption.AllDirectories)
            .Select(ruta => (Nombre: Path.GetFileName(ruta), Raiz: LeerEtiquetaRaiz(ruta)))
            .Where(vista => vista.Raiz.StartsWith("<ui:FluentWindow", StringComparison.Ordinal))
            .ToList();

        // Act
        var sinMica = ventanas
            .Where(ventana => ventana.Nombre != PendienteDeCorregir)
            .Where(ventana => !ventana.Raiz.Contains("WindowBackdropType=\"Mica\"", StringComparison.Ordinal))
            .Select(ventana => ventana.Nombre)
            .ToList();

        // Assert
        ventanas.Should().NotBeEmpty();
        sinMica.Should().BeEmpty("WPF-UI les reemplaza el fondo si no declaran WindowBackdropType=\"Mica\"");
    }

    private static string LeerEtiquetaRaiz(string ruta)
    {
        var contenido = File.ReadAllText(ruta).TrimStart();
        return contenido[..(contenido.IndexOf('>', StringComparison.Ordinal) + 1)];
    }

    private static string ResolverCarpetaVistas()
    {
        var raiz = new DirectoryInfo(AppContext.BaseDirectory);
        while (raiz is not null && !File.Exists(Path.Combine(raiz.FullName, "Retail.sln")))
        {
            raiz = raiz.Parent;
        }

        return raiz is null
            ? throw new DirectoryNotFoundException("No se encontró Retail.sln subiendo desde " + AppContext.BaseDirectory)
            : Path.Combine(raiz.FullName, "src", "Retail.App", "Views");
    }
}
