using FluentAssertions;
using NSubstitute;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Consulta del padrón de ARCA (Módulo 5.6, PA-07, PA-09, PA-15, PA-16): el servicio valida el CUIT y exige la
/// facturación activa antes de salir a la red, y delega el resto en <see cref="IArcaClient"/>.
/// </summary>
public class PadronServiceTests
{
    private const string CuitComercio = "20123456786";
    private const string CuitConsultado = "30712345671";

    private readonly RepositorioEnMemoria<ConfiguracionComercial> _configuraciones = new();
    private readonly IArcaClient _arca = Substitute.For<IArcaClient>();
    private readonly PadronService _sut;

    public PadronServiceTests()
    {
        _sut = new PadronService(_configuraciones, _arca);
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("30712345672")]
    public async Task ConsultarAsync_CuitInvalido_RetornaNoDisponibleSinLlamarAlCliente(string cuit)
    {
        // Arrange
        _configuraciones.Con(ConfiguracionConCuit());

        // Act
        var resultado = await _sut.ConsultarAsync(cuit);

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
        resultado.Motivo.Should().Be("El CUIT no es válido: revisá el número.");
        await _arca.DidNotReceiveWithAnyArgs().ConsultarPadronAsync(default!, default!, default);
    }

    [Fact]
    public async Task ConsultarAsync_SinConfiguracion_RetornaNoDisponibleSinLlamarAlCliente()
    {
        // Act
        var resultado = await _sut.ConsultarAsync(CuitConsultado);

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
        resultado.Motivo.Should().Be("La consulta a ARCA requiere la facturación activa: cargá el CUIT del comercio en Ajustes.");
        await _arca.DidNotReceiveWithAnyArgs().ConsultarPadronAsync(default!, default!, default);
    }

    [Fact]
    public async Task ConsultarAsync_ConfiguracionSinCuit_RetornaNoDisponibleSinLlamarAlCliente()
    {
        // Arrange
        _configuraciones.Con(new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico });

        // Act
        var resultado = await _sut.ConsultarAsync(CuitConsultado);

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
        await _arca.DidNotReceiveWithAnyArgs().ConsultarPadronAsync(default!, default!, default);
    }

    [Fact]
    public async Task ConsultarAsync_CuitConSeparadores_DelegaConElCuitDelComercioYElConsultadoNormalizado()
    {
        // Arrange
        _configuraciones.Con(ConfiguracionConCuit());
        _arca.ConsultarPadronAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ResultadoConsultaPadronDto { Estado = EstadoConsultaPadronEnum.NoEncontrado });

        // Act
        await _sut.ConsultarAsync("30-71234567-1");

        // Assert
        await _arca.Received(1).ConsultarPadronAsync(CuitComercio, CuitConsultado, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConsultarAsync_ClienteDevuelveEncontrado_RetornaElMismoResultado()
    {
        // Arrange
        _configuraciones.Con(ConfiguracionConCuit());
        var esperado = new ResultadoConsultaPadronDto
        {
            Estado = EstadoConsultaPadronEnum.Encontrado,
            Datos = new DatosPadronDto
            {
                RazonSocialONombre = "LIBRERIA EJEMPLO SRL",
                CondicionIva = CondicionIvaEnum.ResponsableInscripto,
                ClaveActiva = true
            },
            Advertencias = ["aviso"]
        };
        _arca.ConsultarPadronAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(esperado);

        // Act
        var resultado = await _sut.ConsultarAsync(CuitConsultado);

        // Assert
        resultado.Should().BeSameAs(esperado);
    }

    [Fact]
    public async Task EstaDisponibleAsync_ConCuitDelComercio_RetornaTrue()
    {
        // Arrange
        _configuraciones.Con(ConfiguracionConCuit());

        // Act
        var disponible = await _sut.EstaDisponibleAsync();

        // Assert
        disponible.Should().BeTrue();
    }

    [Fact]
    public async Task EstaDisponibleAsync_SinConfiguracion_RetornaFalse()
    {
        // Act
        var disponible = await _sut.EstaDisponibleAsync();

        // Assert
        disponible.Should().BeFalse();
    }

    [Fact]
    public async Task EstaDisponibleAsync_ConfiguracionSinCuit_RetornaFalse()
    {
        // Arrange
        _configuraciones.Con(new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico });

        // Act
        var disponible = await _sut.EstaDisponibleAsync();

        // Assert
        disponible.Should().BeFalse();
    }

    private static ConfiguracionComercial ConfiguracionConCuit()
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitComercio);
        return configuracion;
    }
}
