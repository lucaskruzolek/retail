using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.Application.DTOs.Nube;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Xunit;

namespace Retail.App.UnitTests.Services;

public sealed class SincronizacionNubeTests : IDisposable
{
    private readonly IImportacionNubeService _importacion = Substitute.For<IImportacionNubeService>();
    private readonly IBandejaNube _bandeja = Substitute.For<IBandejaNube>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IAvisoFlotanteService _avisos = Substitute.For<IAvisoFlotanteService>();
    private readonly ServiceProvider _proveedor;
    private readonly SincronizacionNube _sut;

    public SincronizacionNubeTests()
    {
        _bandeja.EstaConfigurada.Returns(true);
        _sesion.IdUsuario.Returns(4);
        _proveedor = new ServiceCollection().AddScoped(_ => _importacion).AddScoped(_ => _bandeja).BuildServiceProvider();
        _sut = new SincronizacionNube(
            _proveedor.GetRequiredService<IServiceScopeFactory>(), _sesion, _avisos, NullLogger<SincronizacionNube>.Instance);
    }

    public void Dispose()
    {
        _proveedor.Dispose();
    }

    [Fact]
    public async Task SincronizarAsync_SinAccesoConfigurado_NoImporta()
    {
        _bandeja.EstaConfigurada.Returns(false);

        (await _sut.SincronizarAsync()).Should().Be(EstadoSincronizacionNubeEnum.NoConfigurada);

        _importacion.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task SincronizarAsync_ConNovedades_AvisaCuantasLlegaron()
    {
        _importacion.ImportarAsync(4, Arg.Any<CancellationToken>())
            .Returns(new ResultadoImportacionNubeDto { ListasImportadas = 1, PresupuestosImportados = 2 });

        (await _sut.SincronizarAsync()).Should().Be(EstadoSincronizacionNubeEnum.ConNovedades);

        _avisos.Received(1).Mostrar("Llegó de la nube: 1 lista y 2 presupuestos.", TipoAvisoFlotanteEnum.Exito);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task SincronizarAsync_SinConexion_SoloAvisaSiElUsuarioLoPidio(bool avisar, int avisos)
    {
        _importacion.ImportarAsync(4, Arg.Any<CancellationToken>()).ThrowsAsync(new NubeNoDisponibleException());

        (await _sut.SincronizarAsync(avisar)).Should().Be(EstadoSincronizacionNubeEnum.SinConexion);

        _avisos.ReceivedCalls().Should().HaveCount(avisos);
    }

    [Fact]
    public async Task SincronizarAsync_DosPedidosALaVez_CompartenLaMismaImportacion()
    {
        var espera = new TaskCompletionSource<ResultadoImportacionNubeDto>(TaskCreationOptions.RunContinuationsAsynchronously);
        _importacion.ImportarAsync(4, Arg.Any<CancellationToken>()).Returns(espera.Task);

        var primera = _sut.SincronizarAsync();
        var segunda = _sut.SincronizarAsync();
        espera.SetResult(new ResultadoImportacionNubeDto());
        await Task.WhenAll(primera, segunda);

        await _importacion.Received(1).ImportarAsync(4, Arg.Any<CancellationToken>());
    }
}
