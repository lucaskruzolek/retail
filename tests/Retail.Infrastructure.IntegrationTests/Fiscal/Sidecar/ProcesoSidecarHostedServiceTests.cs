using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Fiscal.Sidecar;

/// <summary>
/// Pruebas del arranque y la detención del sidecar (FE-24) con un lanzador falso: nunca se inicia un proceso real.
/// Las rutas apuntan a archivos temporales vacíos solo para que existan.
/// </summary>
public sealed class ProcesoSidecarHostedServiceTests : IDisposable
{
    private readonly string _directorio = Path.Combine(Path.GetTempPath(), "retail-sidecar-" + Guid.NewGuid().ToString("N"));
    private readonly IArcaClient _arca = Substitute.For<IArcaClient>();
    private readonly LanzadorFalso _lanzador = new();

    public ProcesoSidecarHostedServiceTests()
    {
        Directory.CreateDirectory(Path.Combine(_directorio, "sidecar"));
    }

    public void Dispose()
    {
        Directory.Delete(_directorio, recursive: true);
    }

    [Fact]
    public async Task StartAsync_ConEmulador_NoConsultaSaludNiLanza()
    {
        var servicio = Crear(new ArcaOptions { UseMockArca = true });

        await Arrancar(servicio);

        _lanzador.Lanzamientos.Should().BeEmpty();
        await _arca.DidNotReceiveWithAnyArgs().VerificarSaludAsync(default);
    }

    [Fact]
    public async Task StartAsync_ConSidecarYaSano_NoLanzaNiLoDetieneAlSalir()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(true);
        var servicio = Crear(new ArcaOptions { UseMockArca = false });

        await Arrancar(servicio);
        await servicio.StopAsync(CancellationToken.None);

        _lanzador.Lanzamientos.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_ConSidecarCaidoYRutas_LanzaConLasRutasResueltasYElPuertoDeBaseUrl()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false, false, true);
        var servicio = Crear(new ArcaOptions { UseMockArca = false, BaseUrl = "http://127.0.0.1:8123", EsperaArranqueSegundos = 5 });

        await Arrancar(servicio);

        var lanzamiento = _lanzador.Lanzamientos.Should().ContainSingle().Subject;
        lanzamiento.RutaNode.Should().Be(Path.Combine(_directorio, "sidecar", "node.exe"));
        lanzamiento.RutaSidecar.Should().Be(Path.Combine(_directorio, "sidecar", "sidecar.bundle.js"));
        lanzamiento.Puerto.Should().Be(8123);
        await _arca.Received(3).VerificarSaludAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StopAsync_ConProcesoLanzado_LoDetieneUnaVezYSoloEse()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false, true);
        var servicio = Crear(new ArcaOptions { UseMockArca = false });
        await Arrancar(servicio);

        await servicio.StopAsync(CancellationToken.None);
        await servicio.StopAsync(CancellationToken.None);

        _lanzador.Procesos.Should().ContainSingle().Which.VecesDetenido.Should().Be(1);
    }

    [Fact]
    public async Task StartAsync_ConSidecarCaidoSinRutas_NoLanzaYNoFalla()
    {
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false);
        var servicio = Crear(new ArcaOptions { UseMockArca = false });

        await Arrancar(servicio);

        _lanzador.Lanzamientos.Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_ConProcesoQueTerminaAntesDeResponder_DejaDeEsperarYNoFalla()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false);
        _lanzador.TerminaAlIniciar = true;
        var servicio = Crear(new ArcaOptions { UseMockArca = false, EsperaArranqueSegundos = 30 });

        await Arrancar(servicio);

        await _arca.Received(1).VerificarSaludAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_ConSidecarQueNuncaResponde_TerminaAlVencerLaEspera()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false);
        var servicio = Crear(new ArcaOptions { UseMockArca = false, EsperaArranqueSegundos = 0 });

        await Arrancar(servicio);

        _lanzador.Lanzamientos.Should().ContainSingle();
        await servicio.StopAsync(CancellationToken.None);
        _lanzador.Procesos.Single().VecesDetenido.Should().Be(1);
    }

    [Fact]
    public async Task StartAsync_ConFallaAlLanzar_NoPropagaLaExcepcion()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false);
        _lanzador.Falla = true;
        var servicio = Crear(new ArcaOptions { UseMockArca = false });

        var accion = async () => await Arrancar(servicio);

        await accion.Should().NotThrowAsync();
    }

    [Fact]
    public async Task StopAsync_ConFallaAlDetener_NoPropagaLaExcepcion()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false, true);
        _lanzador.FallaAlDetener = true;
        var servicio = Crear(new ArcaOptions { UseMockArca = false });
        await Arrancar(servicio);

        var accion = async () => await servicio.StopAsync(CancellationToken.None);

        await accion.Should().NotThrowAsync();
    }

    // ---- Supervisión (FE-38 a FE-42) ----
    // El "mundo" simulado: /health responde si hay un sidecar adoptado vivo o algún proceso lanzado que no terminó.

    [Fact]
    public async Task Supervision_ProcesoPropioTermina_LoRelanza()
    {
        CrearArchivosDelSidecar();
        SimularMundo();
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false });
        await Arrancar(servicio);
        _lanzador.Lanzamientos.Should().ContainSingle();

        _lanzador.Procesos[0].HaTerminado = true;

        await EsperarAsync(() => _lanzador.Lanzamientos.Count >= 2);
        _lanzador.Procesos[0].VecesDetenido.Should().Be(1, "el proceso caído se descarta antes de lanzar otro");
        await servicio.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Supervision_SidecarAdoptadoDejaDeResponder_LanzaUnoPropio()
    {
        CrearArchivosDelSidecar();
        SimularMundo();
        _adoptadoVivo = true;
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false });
        await Arrancar(servicio);
        _lanzador.Lanzamientos.Should().BeEmpty("el adoptado respondía");

        _adoptadoVivo = false;

        await EsperarAsync(() => _lanzador.Lanzamientos.Count == 1);
        await servicio.StopAsync(CancellationToken.None);
        _lanzador.Procesos.Single().VecesDetenido.Should().Be(1, "lo lanzado por la supervisión sí es propio y se detiene al salir");
    }

    [Fact]
    public async Task Supervision_UnFalloAislado_NoRelanza()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(true, false, true);
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false });
        await Arrancar(servicio);

        await EsperarAsync(() => _arca.ReceivedCalls().Count() >= 8);
        await servicio.StopAsync(CancellationToken.None);

        _lanzador.Lanzamientos.Should().BeEmpty();
    }

    [Fact]
    public async Task Supervision_BundleQueSeCae_RespetaLaEsperaCreciente()
    {
        CrearArchivosDelSidecar();
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(false);
        _lanzador.TerminaAlIniciar = true;
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false, EsperaArranqueSegundos = 5 }, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(40));
        await Arrancar(servicio);

        await Task.Delay(600);
        await servicio.StopAsync(CancellationToken.None);

        // Esperas de 40, 80, 160 y 320 ms: unos 5 lanzamientos. Sin espera creciente serían decenas.
        _lanzador.Lanzamientos.Count.Should().BeInRange(3, 9);
    }

    [Fact]
    public async Task StopAsync_DetieneLaSupervisionYElProcesoPropio()
    {
        CrearArchivosDelSidecar();
        SimularMundo();
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false });
        await Arrancar(servicio);

        await servicio.StopAsync(CancellationToken.None);

        servicio.Supervision.IsCompleted.Should().BeTrue();
        _lanzador.Procesos.Single().VecesDetenido.Should().Be(1);
        var consultas = _arca.ReceivedCalls().Count();
        await Task.Delay(100);
        _arca.ReceivedCalls().Count().Should().Be(consultas, "detenida la supervisión no se consulta más /health");
    }

    [Fact]
    public async Task UseMockArca_NoSupervisa()
    {
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = true });

        await Arrancar(servicio);
        await servicio.Supervision.WaitAsync(TimeSpan.FromSeconds(5));

        await _arca.DidNotReceiveWithAnyArgs().VerificarSaludAsync(default);
        _lanzador.Lanzamientos.Should().BeEmpty();
    }

    [Fact]
    public async Task SolicitarVerificacion_ConSidecarCaido_RelanzaSinEsperarElCiclo()
    {
        CrearArchivosDelSidecar();
        SimularMundo();
        _adoptadoVivo = true;
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false }, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        await Arrancar(servicio);
        _adoptadoVivo = false;

        _senal.SolicitarVerificacion();

        await EsperarAsync(() => _lanzador.Lanzamientos.Count == 1);
        await servicio.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task SolicitarVerificacion_ConSidecarSano_NoRelanza()
    {
        CrearArchivosDelSidecar();
        SimularMundo();
        _adoptadoVivo = true;
        var servicio = CrearSupervisando(new ArcaOptions { UseMockArca = false }, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        await Arrancar(servicio);

        _senal.SolicitarVerificacion();
        _senal.SolicitarVerificacion();

        await EsperarAsync(() => _arca.ReceivedCalls().Count() >= 2);
        await servicio.StopAsync(CancellationToken.None);
        _lanzador.Lanzamientos.Should().BeEmpty();
    }

    private readonly SenalSupervisionSidecar _senal = new();
    private volatile bool _adoptadoVivo;

    private void SimularMundo()
    {
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(_ =>
            Task.FromResult(_adoptadoVivo || _lanzador.Procesos.ToArray().Any(proceso => !proceso.HaTerminado)));
    }

    private ProcesoSidecarHostedService CrearSupervisando(ArcaOptions opciones, TimeSpan? intervalo = null, TimeSpan? esperaBase = null)
    {
        return new ProcesoSidecarHostedService(
            _arca,
            Options.Create(opciones),
            _lanzador,
            NullLogger<ProcesoSidecarHostedService>.Instance,
            _directorio,
            TimeSpan.FromMilliseconds(5),
            intervalo ?? TimeSpan.FromMilliseconds(10),
            esperaBase ?? TimeSpan.FromMilliseconds(10),
            _senal);
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion())
        {
            if (DateTime.UtcNow > limite)
            {
                throw new TimeoutException("La condición no se cumplió en 5 s.");
            }

            await Task.Delay(10);
        }
    }

    private ProcesoSidecarHostedService Crear(ArcaOptions opciones)
    {
        return new ProcesoSidecarHostedService(
            _arca,
            Options.Create(opciones),
            _lanzador,
            NullLogger<ProcesoSidecarHostedService>.Instance,
            _directorio,
            TimeSpan.FromMilliseconds(5));
    }

    private static async Task Arrancar(ProcesoSidecarHostedService servicio)
    {
        await servicio.StartAsync(CancellationToken.None);
        await servicio.Arranque;
    }

    private void CrearArchivosDelSidecar()
    {
        File.WriteAllText(Path.Combine(_directorio, "sidecar", "node.exe"), string.Empty);
        File.WriteAllText(Path.Combine(_directorio, "sidecar", "sidecar.bundle.js"), string.Empty);
    }

    private sealed record Lanzamiento(string RutaNode, string RutaSidecar, int Puerto);

    private sealed class LanzadorFalso : ILanzadorSidecar
    {
        public List<Lanzamiento> Lanzamientos { get; } = [];

        public List<ProcesoFalso> Procesos { get; } = [];

        public bool TerminaAlIniciar { get; set; }

        public bool Falla { get; set; }

        public bool FallaAlDetener { get; set; }

        public IProcesoSidecar Iniciar(string rutaNode, string rutaSidecar, int puerto, Action<string> alSalida, Action<string> alError)
        {
            if (Falla)
            {
                throw new InvalidOperationException("No se pudo iniciar.");
            }

            Lanzamientos.Add(new Lanzamiento(rutaNode, rutaSidecar, puerto));
            var proceso = new ProcesoFalso(TerminaAlIniciar, FallaAlDetener);
            Procesos.Add(proceso);
            return proceso;
        }
    }

    private sealed class ProcesoFalso : IProcesoSidecar
    {
        private readonly bool _fallaAlDetener;

        public ProcesoFalso(bool terminado, bool fallaAlDetener)
        {
            HaTerminado = terminado;
            _fallaAlDetener = fallaAlDetener;
        }

        public bool HaTerminado { get; set; }

        public int? CodigoSalida => HaTerminado ? 1 : null;

        public int VecesDetenido { get; private set; }

        public void Detener()
        {
            VecesDetenido++;
            if (_fallaAlDetener)
            {
                throw new InvalidOperationException("No se pudo detener.");
            }
        }

        public void Dispose()
        {
        }
    }
}
