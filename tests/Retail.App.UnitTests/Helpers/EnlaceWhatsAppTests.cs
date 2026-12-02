using FluentAssertions;
using Retail.App.Helpers;
using Xunit;

namespace Retail.App.UnitTests.Helpers;

public class EnlaceWhatsAppTests
{
    [Fact]
    public void Crear_ConTelefonoYTexto_ArmaElEnlaceDelChat()
    {
        var enlace = EnlaceWhatsApp.Crear("5491143219876", "Hola");

        enlace.Should().NotBeNull();
        enlace!.AbsoluteUri.Should().Be("https://wa.me/5491143219876?text=Hola");
    }

    [Fact]
    public void Crear_SinTelefonoYConTexto_ArmaElEnlaceDelSelectorDeContactos()
    {
        var enlace = EnlaceWhatsApp.Crear(null, "Hola");

        enlace!.AbsoluteUri.Should().Be("https://wa.me/?text=Hola");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Crear_ConTelefonoYSinTexto_NoAgregaElParametroText(string? texto)
    {
        var enlace = EnlaceWhatsApp.Crear("5491143219876", texto);

        enlace!.AbsoluteUri.Should().Be("https://wa.me/5491143219876");
    }

    [Fact]
    public void Crear_TextoConCaracteresEspeciales_LosCodificaParaLaUrl()
    {
        var texto = "Pedido #12 & más\n• Lápiz × 3 *urgente*";

        var enlace = EnlaceWhatsApp.Crear("549", texto);

        var consulta = enlace!.Query;
        consulta.Should().NotContain(" ").And.NotContain("#").And.NotContain("&").And.NotContain("\n");
        consulta.Should().Contain("%23").And.Contain("%26").And.Contain("%0A").And.Contain("%C3%A1").And.Contain("%C3%97");
        Uri.UnescapeDataString(consulta["?text=".Length..]).Should().Be(texto);
    }

    [Fact]
    public void Crear_UrlQueSuperaElTope_DevuelveNull()
    {
        var texto = new string('a', EnlaceWhatsApp.LongitudMaximaUrl);

        EnlaceWhatsApp.Crear("5491143219876", texto).Should().BeNull();
    }

    [Fact]
    public void Crear_UrlJustoEnElTope_DevuelveElEnlace()
    {
        var baseUrl = "https://wa.me/5491143219876?text=";
        var texto = new string('a', EnlaceWhatsApp.LongitudMaximaUrl - baseUrl.Length);

        EnlaceWhatsApp.Crear("5491143219876", texto).Should().NotBeNull();
    }
}
