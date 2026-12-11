using System.Text;
using System.Text.Json;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Services;
using Retail.Application.Validators;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class LectorManifiestoTests
{
    private static readonly byte[] Firma = [1, 2, 3];

    private readonly IFuenteActualizaciones _fuente = Substitute.For<IFuenteActualizaciones>();
    private readonly IVerificadorFirma _verificador = Substitute.For<IVerificadorFirma>();
    private readonly LectorManifiesto _sut;

    public LectorManifiestoTests()
    {
        _verificador.EsValida(Arg.Any<byte[]>(), Arg.Any<byte[]>()).Returns(true);
        _sut = new LectorManifiesto(_fuente, _verificador, new ManifiestoActualizacionValidator());
    }

    private static string JsonValido(string version = "1.3.0") =>
        $$"""
        {
          "version": "{{version}}",
          "publicado": "2026-12-01T18:00:00Z",
          "paquete": "paquetes/{{version}}/Retail-POS-win-x64.zip",
          "sha256": "{{new string('a', 64)}}",
          "tamanoBytes": 1000,
          "ultimaMigracion": "20261128153000_AgregarCondicionIva",
          "notas": "Facturación",
          "campoDeUnaVersionFutura": 42
        }
        """;

    private void Devolver(string contenido) =>
        _fuente.ObtenerManifiestoAsync("piloto", Arg.Any<CancellationToken>())
            .Returns(new ManifiestoFirmadoDto(Encoding.UTF8.GetBytes(contenido), Firma));

    [Fact]
    public async Task LeerAsync_ManifiestoFirmadoYValido_DevuelveElDto()
    {
        Devolver(JsonValido());

        var manifiesto = await _sut.LeerAsync("piloto");

        manifiesto.Version.Should().Be("1.3.0");
        manifiesto.Publicado.Should().Be(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
        manifiesto.Paquete.Should().Be("paquetes/1.3.0/Retail-POS-win-x64.zip");
        manifiesto.TamanoBytes.Should().Be(1000);
        manifiesto.UltimaMigracion.Should().Be("20261128153000_AgregarCondicionIva");
        manifiesto.Notas.Should().Be("Facturación");
    }

    [Fact]
    public async Task LeerAsync_FirmaInvalida_LanzaManifiestoInvalidoSinDeserializar()
    {
        Devolver("esto ni siquiera es JSON");
        _verificador.EsValida(Arg.Any<byte[]>(), Arg.Any<byte[]>()).Returns(false);

        var accion = () => _sut.LeerAsync("piloto");

        // Si hubiera deserializado primero, el error sería de JSON; el mensaje prueba que se verificó la firma antes.
        (await accion.Should().ThrowAsync<ManifiestoInvalidoException>()).Which.Message.Should().Contain("firma");
    }

    [Fact]
    public async Task LeerAsync_JsonMalFormado_LanzaManifiestoInvalido()
    {
        Devolver("{ esto no es json");

        var accion = () => _sut.LeerAsync("piloto");

        (await accion.Should().ThrowAsync<ManifiestoInvalidoException>()).Which.Message.Should().Contain("JSON");
    }

    [Fact]
    public async Task LeerAsync_JsonNull_LanzaManifiestoInvalido()
    {
        Devolver("null");

        var accion = () => _sut.LeerAsync("piloto");

        await accion.Should().ThrowAsync<ManifiestoInvalidoException>();
    }

    [Fact]
    public async Task LeerAsync_ContenidoQueNoPasaLaValidacion_LanzaManifiestoInvalidoConElMotivo()
    {
        Devolver(JsonValido().Replace("paquetes/1.3.0/Retail-POS-win-x64.zip", "../afuera.zip"));

        var accion = () => _sut.LeerAsync("piloto");

        (await accion.Should().ThrowAsync<ManifiestoInvalidoException>()).Which.Message.Should().Contain("paquete");
    }

    [Fact]
    public async Task LeerAsync_FaltanCampos_LanzaManifiestoInvalido()
    {
        Devolver(JsonSerializer.Serialize(new { version = "1.3.0" }));

        var accion = () => _sut.LeerAsync("piloto");

        await accion.Should().ThrowAsync<ManifiestoInvalidoException>();
    }

    [Fact]
    public async Task LeerAsync_ErrorDeRed_PropagaHttpRequestException()
    {
        _fuente.ObtenerManifiestoAsync("piloto", Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin conexión"));

        var accion = () => _sut.LeerAsync("piloto");

        await accion.Should().ThrowAsync<HttpRequestException>();
    }
}
