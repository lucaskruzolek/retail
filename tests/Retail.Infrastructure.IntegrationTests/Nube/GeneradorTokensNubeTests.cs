using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Retail.Infrastructure.Nube;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Nube;

public class GeneradorTokensNubeTests
{
    [Fact]
    public void Generar_AmbosTokens_LlevanSuRolElVencimientoYUnaFirmaValida()
    {
        var ahora = new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

        var tokens = GeneradorTokensNube.Generar(ahora, TimeSpan.FromDays(180));

        var clave = JsonNode.Parse(tokens.ClaveDeFirma)!;
        using var publica = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Leer(clave["x"]!.GetValue<string>()), Y = Leer(clave["y"]!.GetValue<string>()) }
        });

        foreach (var (token, rol) in new[] { (tokens.TokenRetail, "retail_sync"), (tokens.TokenAgente, "agente") })
        {
            var partes = token.Split('.');
            JsonNode.Parse(Leer(partes[0]))!["kid"]!.GetValue<string>().Should().Be(clave["kid"]!.GetValue<string>());
            var contenido = JsonNode.Parse(Leer(partes[1]))!;
            contenido["role"]!.GetValue<string>().Should().Be(rol);
            contenido["exp"]!.GetValue<long>().Should().Be(ahora.AddDays(180).ToUnixTimeSeconds());
            publica.VerifyData(Encoding.ASCII.GetBytes($"{partes[0]}.{partes[1]}"), Leer(partes[2]), HashAlgorithmName.SHA256).Should().BeTrue();
        }
    }

    private static byte[] Leer(string base64Url)
    {
        var base64 = base64Url.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '='));
    }
}
