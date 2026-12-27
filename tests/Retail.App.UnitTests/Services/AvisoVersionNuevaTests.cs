using System.Net.Http;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Navegacion;
using Retail.App.Services;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.Services;

/// <summary>Aviso de versión nueva al abrir Retail: solo al Gerente y solo si hay algo que decidir.</summary>
public class AvisoVersionNuevaTests
{
    private readonly IActualizacionService _servicio = Substitute.For<IActualizacionService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IActualizacionDialogService _dialogos = Substitute.For<IActualizacionDialogService>();
    private readonly INavegacionSecciones _navegacion = Substitute.For<INavegacionSecciones>();

    public AvisoVersionNuevaTests()
    {
        _sesion.EsGerente.Returns(true);
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).Returns(Disponible(true));
        _servicio.ListarAsync(1, Arg.Any<CancellationToken>()).Returns([]);
    }

    private AvisoVersionNueva Crear()
    {
        var servicios = new ServiceCollection();
        servicios.AddScoped(_ => _servicio);
        return new AvisoVersionNueva(
            servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _sesion,
            _dialogos,
            _navegacion,
            NullLogger<AvisoVersionNueva>.Instance);
    }

    private static ActualizacionDisponibleDto Disponible(bool hayVersionNueva) =>
        new("1.3.0", "1.4.0", new DateTimeOffset(2026, 12, 2, 13, 30, 0, TimeSpan.Zero), null, false, hayVersionNueva);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MostrarSiHayAsync_HayVersionNueva_AvisaYVaAAjustesSoloSiAcepta(bool acepta)
    {
        _dialogos.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(acepta);

        await Crear().MostrarSiHayAsync();

        _dialogos.Received(1).Confirmar(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("1.4.0") && m.Contains("Ajustes")));
        _navegacion.Received(acepta ? 1 : 0).IrA("ajustes");
    }

    [Fact]
    public async Task MostrarSiHayAsync_NoEsGerente_NoConsultaNiAvisa()
    {
        _sesion.EsGerente.Returns(false);

        await Crear().MostrarSiHayAsync();

        _servicio.ReceivedCalls().Should().BeEmpty();
        _dialogos.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task MostrarSiHayAsync_SinVersionNueva_NoAvisa()
    {
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).Returns(Disponible(false));

        await Crear().MostrarSiHayAsync();

        _dialogos.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task MostrarSiHayAsync_YaAprobadaParaEstaNoche_NoAvisa()
    {
        _servicio.ListarAsync(1, Arg.Any<CancellationToken>()).Returns(
        [
            new RegistroActualizacionDto
            {
                IdRegistroActualizacion = 1,
                Version = "1.4.0",
                Estado = EstadoActualizacionEnum.Aprobada,
                FechaProgramadaUtc = new DateTime(2026, 12, 4, 1, 0, 0, DateTimeKind.Utc),
                NombreUsuarioAprobo = "gerente",
                FechaAprobacionUtc = new DateTime(2026, 12, 3, 20, 0, 0, DateTimeKind.Utc),
            },
        ]);

        await Crear().MostrarSiHayAsync();

        _dialogos.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task MostrarSiHayAsync_SinInternet_NoAvisaNiLanza()
    {
        _servicio.ConsultarAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("sin conexión"));

        await Crear().MostrarSiHayAsync();

        _dialogos.ReceivedCalls().Should().BeEmpty();
    }
}
