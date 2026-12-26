using Retail.Infrastructure.Nube;

namespace Retail.Cli.Comandos;

/// <summary>
/// <c>generar-tokens-nube</c>: crea la clave de firma y los tokens de acceso a la nube, y los muestra una única vez. No
/// guarda nada ni usa la red.
/// </summary>
internal static class ComandoGenerarTokensNube
{
    private static readonly TimeSpan Vigencia = TimeSpan.FromDays(180);

    public static int Ejecutar()
    {
        var tokens = GeneradorTokensNube.Generar(DateTimeOffset.UtcNow, Vigencia);

        Console.WriteLine("Estos valores son secretos y no se vuelven a mostrar. Los pasos están en docs/SINCRONIZACION_NUBE.md.");
        Console.WriteLine();
        Console.WriteLine("1. Clave de firma, para importar en Supabase (después no hace falta conservarla):");
        Console.WriteLine(tokens.ClaveDeFirma);
        Console.WriteLine();
        Console.WriteLine("2. Token de Retail, para Retail.Cli cifrar-token-nube en cada PC:");
        Console.WriteLine(tokens.TokenRetail);
        Console.WriteLine();
        Console.WriteLine("3. Token de los agentes, para el environment de Claude Code:");
        Console.WriteLine(tokens.TokenAgente);
        Console.WriteLine();
        Console.WriteLine($"Los tokens vencen el {tokens.Vence.ToLocalTime():dd/MM/yyyy}.");

        return CodigoSalida.Exito;
    }
}
