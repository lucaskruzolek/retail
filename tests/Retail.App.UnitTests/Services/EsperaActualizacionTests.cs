using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.Services;

/// <summary>
/// Espera de la versión nueva con la sesión ya cerrada (AU-20). Las esperas se reemplazan, así que nada tarda de verdad.
/// </summary>
public class EsperaActualizacionTests
{
    private static readonly AvanceActualizacionDto ServidorTrabajando = new(true, true, false, new ProgresoActualizacionDto(42, "Descargando"));
    private static readonly AvanceActualizacionDto FaltaEstaPc = new(false, false, false);
    private static readonly AvanceActualizacionDto Lista = new(false, false, true);

    private readonly IActualizacionService _servicio = Substitute.For<IActualizacionService>();
    private readonly ITareaActualizacion _tarea = Substitute.For<ITareaActualizacion>();

    private EsperaActualizacion Crear()
    {
        var servicios = new ServiceCollection();
        servicios.AddScoped(_ => _servicio);
        return new EsperaActualizacion(
            servicios.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _tarea,
            NullLogger<EsperaActualizacion>.Instance,
            esperar: (_, _) => Task.CompletedTask);
    }

    [Fact]
    public async Task EsperarAsync_ElServidorTermina_PideLaTareaDeEstaPcYEsperaLaVersionNueva()
    {
        _tarea.Solicitar().Returns(true);
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>())
            .Returns(ServidorTrabajando, ServidorTrabajando, FaltaEstaPc, Lista);

        var resultado = await Crear().EsperarAsync(null);

        resultado.Actualizada.Should().BeTrue();
        _tarea.Received(1).Solicitar();
    }

    [Fact]
    public async Task EsperarAsync_LaTareaYaEstaCorriendo_NoLaPideDeNuevo()
    {
        _tarea.EstaEnEjecucion().Returns(true);
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>()).Returns(FaltaEstaPc, Lista);

        (await Crear().EsperarAsync(null)).Actualizada.Should().BeTrue();

        _tarea.DidNotReceive().Solicitar();
    }

    [Fact]
    public async Task EsperarAsync_NoSePuedeIniciarLaTarea_DejaDeEsperar()
    {
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>()).Returns(FaltaEstaPc);

        (await Crear().EsperarAsync(null)).Actualizada.Should().BeFalse();
    }

    [Fact]
    public async Task EsperarAsync_LaTareaTerminaSinCambiarLaVersion_SeRindeTrasDosIntentos()
    {
        _tarea.Solicitar().Returns(true);
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>()).Returns(FaltaEstaPc);

        (await Crear().EsperarAsync(null)).Actualizada.Should().BeFalse();

        _tarea.Received(2).Solicitar();
    }

    [Fact]
    public async Task EsperarAsync_ElServidorFallaYVuelveAtras_DejaDeEsperarSinPedirLaTarea()
    {
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>())
            .Returns(
                ServidorTrabajando,
                FaltaEstaPc with { UltimoEstado = EstadoActualizacionEnum.Fallida, UltimoDetalle = "No se pudo migrar." });

        (await Crear().EsperarAsync(null)).Should().Be(new ResultadoEspera(false, "No se pudo migrar."));

        _tarea.DidNotReceive().Solicitar();
    }

    [Fact]
    public async Task EsperarAsync_ElServidorNuncaEmpieza_InsisteYExplicaQueHacer()
    {
        var sinEmpezar = ServidorTrabajando with { Progreso = null };
        _tarea.Solicitar().Returns(true);
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>())
            .Returns(sinEmpezar, FaltaEstaPc with { UltimoEstado = EstadoActualizacionEnum.Aprobada });

        var resultado = await Crear().EsperarAsync(null);

        resultado.Should().Be(new ResultadoEspera(false, EsperaActualizacion.MotivoServidorNoEmpezo));
        _tarea.Received(1).Solicitar();
    }

    [Fact]
    public async Task EsperarAsync_ElServidorTrabajaYDespuesEstaPc_InformaElAvanceDeCadaUno()
    {
        _tarea.EstaEnEjecucion().Returns(true);
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>()).Returns(
            ServidorTrabajando,
            FaltaEstaPc with { Progreso = new ProgresoActualizacionDto(90, "Activando") },
            Lista);
        var progreso = Substitute.For<IProgress<ProgresoActualizacionDto>>();

        await Crear().EsperarAsync(progreso);

        Received.InOrder(() =>
        {
            progreso.Report(new ProgresoActualizacionDto(42, "Descargando"));
            progreso.Report(new ProgresoActualizacionDto(90, "Activando"));
        });
    }

    [Fact]
    public async Task EsperarAsync_LaBaseNoResponde_SigueEsperando()
    {
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>()).Returns(
            _ => throw new InvalidOperationException("Sin conexión"),
            _ => Lista);

        (await Crear().EsperarAsync(null)).Actualizada.Should().BeTrue();
    }

    [Fact]
    public async Task ServidorAplicandoAsync_LaBaseNoResponde_DevuelveFalso()
    {
        _servicio.ObtenerAvanceAsync(Arg.Any<CancellationToken>())
            .Returns<AvanceActualizacionDto>(_ => throw new InvalidOperationException("Sin conexión"));

        (await Crear().ServidorAplicandoAsync()).Should().BeFalse();
    }
}
