namespace Retail.Infrastructure.Security;

/// <summary>
/// Cifra y descifra el token de acceso a la nube que guarda <c>appsettings.local.json</c> (<c>Nube:TokenCifrado</c>), con el
/// mismo mecanismo que la contraseña de SQL Server (<see cref="ProtectorCredencialSql"/>).
/// </summary>
public static class ProtectorTokenNube
{
    private const string Entropia = "Retail.POS.Nube";

    private const string MensajeNoSePuedeDescifrar =
        "El token de la nube guardado en appsettings.local.json no se puede descifrar en esta PC: vuelva a generarlo con Retail.Cli cifrar-token-nube.";

    public static string Cifrar(string token)
    {
        return ProtectorDpapi.Cifrar(token, Entropia);
    }

    public static string Descifrar(string base64)
    {
        return ProtectorDpapi.Descifrar(base64, Entropia, MensajeNoSePuedeDescifrar);
    }
}
