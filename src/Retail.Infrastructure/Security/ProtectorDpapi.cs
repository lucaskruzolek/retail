using System.Security.Cryptography;
using System.Text;

namespace Retail.Infrastructure.Security;

/// <summary>
/// Cifra secretos de la configuración local con DPAPI y alcance de equipo: el texto cifrado solo sirve en la PC que lo
/// generó. La entropía separa un uso de otro (la contraseña de la base, el token de la nube).
/// </summary>
internal static class ProtectorDpapi
{
    private const string MensajeSoloWindows = "La protección de los secretos de la configuración requiere Windows (DPAPI).";

    public static string Cifrar(string secreto, string entropia)
    {
        ArgumentException.ThrowIfNullOrEmpty(secreto);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(MensajeSoloWindows);
        }

        var cifrado = ProtectedData.Protect(Encoding.UTF8.GetBytes(secreto), Encoding.UTF8.GetBytes(entropia), DataProtectionScope.LocalMachine);
        return Convert.ToBase64String(cifrado);
    }

    /// <exception cref="InvalidOperationException">El valor no es base64 o no corresponde a esta PC o a esta entropía.</exception>
    public static string Descifrar(string base64, string entropia, string mensajeDeError)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(base64);
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException(MensajeSoloWindows);
        }

        try
        {
            var plano = ProtectedData.Unprotect(Convert.FromBase64String(base64.Trim()), Encoding.UTF8.GetBytes(entropia), DataProtectionScope.LocalMachine);
            return Encoding.UTF8.GetString(plano);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new InvalidOperationException(mensajeDeError, ex);
        }
    }
}
