using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Retail.Infrastructure.Nube;

/// <summary>
/// Crea una clave de firma y los dos tokens de acceso a la nube: el de Retail y el de los agentes. Supabase los acepta una
/// vez que se importa la clave en su panel. La clave no se guarda: con ella se podría firmar un token de cualquier rol.
/// </summary>
public static class GeneradorTokensNube
{
    public const string RolRetail = "retail_sync";
    public const string RolAgente = "agente";

    private static readonly string[] UsosDeLaClave = ["sign", "verify"];

    public static TokensNube Generar(DateTimeOffset ahora, TimeSpan vigencia)
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parametros = clave.ExportParameters(includePrivateParameters: true);
        var kid = Guid.NewGuid().ToString();
        var vence = ahora + vigencia;

        var claveJson = JsonSerializer.Serialize(new
        {
            kty = "EC",
            kid,
            use = "sig",
            key_ops = UsosDeLaClave,
            alg = "ES256",
            ext = true,
            d = Base64Url(parametros.D!),
            crv = "P-256",
            x = Base64Url(parametros.Q.X!),
            y = Base64Url(parametros.Q.Y!)
        });

        return new TokensNube(claveJson, Firmar(clave, kid, RolRetail, ahora, vence), Firmar(clave, kid, RolAgente, ahora, vence), vence);
    }

    private static string Firmar(ECDsa clave, string kid, string rol, DateTimeOffset ahora, DateTimeOffset vence)
    {
        var encabezado = JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid, typ = "JWT" });
        var contenido = JsonSerializer.SerializeToUtf8Bytes(new { role = rol, iat = ahora.ToUnixTimeSeconds(), exp = vence.ToUnixTimeSeconds() });
        var firmado = $"{Base64Url(encabezado)}.{Base64Url(contenido)}";
        return $"{firmado}.{Base64Url(clave.SignData(Encoding.ASCII.GetBytes(firmado), HashAlgorithmName.SHA256))}";
    }

    private static string Base64Url(byte[] datos)
    {
        return Convert.ToBase64String(datos).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
