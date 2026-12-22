using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Xunit;

namespace Retail.App.UnitTests.Services;

/// <summary>
/// Cierre de la aplicación: la sesión debe quedar cerrada antes de que el proceso termine.
/// </summary>
public sealed class CierreOrdenadoTests : IDisposable
{
    private readonly ISesionService _sesiones = Substitute.For<ISesionService>();
    private readonly ITareaActualizacion _tarea = Substitute.For<ITareaActualizacion>();
    private readonly IHost _host = Substitute.For<IHost>();
    private readonly LatidoSesion _latido;
    private readonly CierreOrdenado _cierre;

    public CierreOrdenadoTests()
    {
        var servicios = new ServiceCollection();
        servicios.AddScoped(_ => _sesiones);
        servicios.AddSingleton(_host);
        var proveedor = servicios.BuildServiceProvider();

        _latido = new LatidoSesion(
            proveedor.GetRequiredService<IServiceScopeFactory>(),
            new EstadoMantenimiento(),
            Substitute.For<IAvisosSesion>(),
            NullLogger<LatidoSesion>.Instance);
        _cierre = new CierreOrdenado(proveedor, _latido, _tarea, NullLogger<CierreOrdenado>.Instance);
    }

    public void Dispose() => _latido.Dispose();

    [Fact]
    public async Task EjecutarAsync_EsperadoDesdeUnHiloConContextoQueNoAtiende_CierraLaSesionSinTrabarse()
    {
        // Reproduce App.OnExit: el hilo de la UI queda bloqueado y su Dispatcher ya no ejecuta continuaciones.
        _latido.Iniciar(7, 3);
        var termino = false;
        var hilo = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new ContextoQueNoAtiende());
            termino = _cierre.EjecutarAsync().Wait(TimeSpan.FromSeconds(5));
        });

        hilo.Start();
        hilo.Join();

        termino.Should().BeTrue();
        await _sesiones.Received(1).CerrarAsync(7, 3, Arg.Any<CancellationToken>());
        await _host.Received(1).StopAsync(Arg.Any<CancellationToken>());
        _tarea.Received(1).Solicitar();
    }

    [Fact]
    public async Task EjecutarAsync_DosVeces_CierraUnaSola()
    {
        _latido.Iniciar(7, 3);

        await Task.WhenAll(_cierre.EjecutarAsync(), _cierre.EjecutarAsync());

        await _sesiones.Received(1).CerrarAsync(7, 3, Arg.Any<CancellationToken>());
        _cierre.Terminado.Should().BeTrue();
    }

    [Fact]
    public async Task EjecutarAsync_FallaUnPaso_SigueConLosDemas()
    {
        _latido.Iniciar(7, 3);
        _host.StopAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("falla"));

        await _cierre.EjecutarAsync();

        _tarea.Received(1).Solicitar();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task EjecutarAsync_SinSesionOConWindowsApagandose_NoPideLaActualizacion(bool conSesion, bool apagandose)
    {
        if (conSesion)
        {
            _latido.Iniciar(7, 3);
        }

        _cierre.OmitirActualizacion = apagandose;

        await _cierre.EjecutarAsync();

        _tarea.DidNotReceive().Solicitar();
    }

    private sealed class ContextoQueNoAtiende : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }
}
