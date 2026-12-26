using Retail.Cli.Consola;
using Retail.Infrastructure.Configuracion;
using Retail.Infrastructure.Security;

namespace Retail.Cli.Comandos;

/// <summary>
/// <c>cifrar-token-nube</c>: cifra el token de acceso a la nube para pegarlo en <c>appsettings.local.json</c>. Como
/// <c>cifrar-password</c>, el resultado solo sirve en ESTA PC y no necesita la base.
/// </summary>
internal static class ComandoCifrarTokenNube
{
    public static int Ejecutar()
    {
        var token = EntradaConsola.LeerSecretoConfirmado("Token de la nube")?.Trim();
        if (string.IsNullOrEmpty(token))
        {
            Console.Error.WriteLine("El token no puede estar vacío.");
            return CodigoSalida.UsoIncorrecto;
        }

        Console.WriteLine();
        Console.WriteLine($"Agregue esto a {ConfiguracionLocal.ObtenerRutaArchivo()}:");
        Console.WriteLine();
        Console.WriteLine("  \"Nube\": {");
        Console.WriteLine($"    \"TokenCifrado\": \"{ProtectorTokenNube.Cifrar(token)}\"");
        Console.WriteLine("  }");
        Console.WriteLine();
        Console.WriteLine("El valor solo se puede descifrar en esta PC.");

        return CodigoSalida.Exito;
    }
}
