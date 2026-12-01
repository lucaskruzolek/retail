using FluentAssertions;
using Retail.App.Services;
using Xunit;

namespace Retail.App.UnitTests.Services;

/// <summary>
/// Avisos flotantes no bloqueantes: se agregan, se ocultan solos al vencer su tiempo, respetan el tope de tres y se pueden
/// cerrar antes. El tiempo lo controla un reloj de prueba: ninguna prueba espera de verdad.
/// </summary>
public class AvisoFlotanteServiceTests
{
    /// <summary>Reloj cuyo tiempo avanza solo cuando la prueba lo pide; los temporizadores que crea se disparan al vencer.</summary>
    private sealed class RelojManual : TimeProvider
    {
        private readonly List<TemporizadorManual> _temporizadores = new();
        private TimeSpan _transcurrido = TimeSpan.Zero;

        public int TemporizadoresVivos => _temporizadores.Count(t => !t.Liberado);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var temporizador = new TemporizadorManual(callback, state, _transcurrido + dueTime);
            _temporizadores.Add(temporizador);
            return temporizador;
        }

        public void Avanzar(TimeSpan tiempo)
        {
            _transcurrido += tiempo;
            foreach (var vencido in _temporizadores.Where(t => !t.Liberado && t.Vencimiento <= _transcurrido).ToList())
            {
                vencido.Disparar();
            }
        }
    }

    private sealed class TemporizadorManual : ITimer
    {
        private readonly TimerCallback _callback;
        private readonly object? _state;

        public TemporizadorManual(TimerCallback callback, object? state, TimeSpan vencimiento)
        {
            _callback = callback;
            _state = state;
            Vencimiento = vencimiento;
        }

        public TimeSpan Vencimiento { get; }

        public bool Liberado { get; private set; }

        public void Disparar() => _callback(_state);

        public bool Change(TimeSpan dueTime, TimeSpan period) => !Liberado;

        public void Dispose() => Liberado = true;

        public ValueTask DisposeAsync()
        {
            Liberado = true;
            return ValueTask.CompletedTask;
        }
    }

    private static (AvisoFlotanteService Servicio, RelojManual Reloj) Crear()
    {
        var reloj = new RelojManual();
        return (new AvisoFlotanteService(reloj, accion => accion()), reloj);
    }

    [Fact]
    public void Mostrar_ConTexto_LoAgregaALosActivos()
    {
        var (servicio, _) = Crear();

        servicio.Mostrar("Turno abierto", TipoAvisoFlotanteEnum.Exito);

        servicio.Activos.Should().ContainSingle()
            .Which.Should().Match<AvisoFlotante>(a => a.Texto == "Turno abierto" && a.Tipo == TipoAvisoFlotanteEnum.Exito);
    }

    [Fact]
    public void Mostrar_SinTipo_EsInformativo()
    {
        var (servicio, _) = Crear();

        servicio.Mostrar("Dato");

        servicio.Activos.Single().Tipo.Should().Be(TipoAvisoFlotanteEnum.Informacion);
    }

    [Fact]
    public void Mostrar_ConTextoConEspacios_LoRecorta()
    {
        var (servicio, _) = Crear();

        servicio.Mostrar("  Guardado \n");

        servicio.Activos.Single().Texto.Should().Be("Guardado");
    }

    [Fact]
    public void Mostrar_Exito_SeOcultaALosCincoSegundos()
    {
        var (servicio, reloj) = Crear();
        servicio.Mostrar("Guardado", TipoAvisoFlotanteEnum.Exito);

        reloj.Avanzar(TimeSpan.FromMilliseconds(4999));
        servicio.Activos.Should().HaveCount(1);

        reloj.Avanzar(TimeSpan.FromMilliseconds(1));
        servicio.Activos.Should().BeEmpty();
    }

    [Fact]
    public void Mostrar_Advertencia_DuraMasQueUnExito()
    {
        var (servicio, reloj) = Crear();
        servicio.Mostrar("Seleccione un artículo", TipoAvisoFlotanteEnum.Advertencia);

        reloj.Avanzar(TimeSpan.FromSeconds(11));
        servicio.Activos.Should().HaveCount(1);

        reloj.Avanzar(TimeSpan.FromSeconds(1));
        servicio.Activos.Should().BeEmpty();
    }

    [Fact]
    public void Mostrar_ConDuracionExplicita_LaRespetaEnLugarDeLaDelTipo()
    {
        var (servicio, reloj) = Crear();
        servicio.Mostrar("PDF guardado en C:\\x.pdf", TipoAvisoFlotanteEnum.Exito, TimeSpan.FromSeconds(10));

        reloj.Avanzar(TimeSpan.FromSeconds(9));
        servicio.Activos.Should().HaveCount(1);

        reloj.Avanzar(TimeSpan.FromSeconds(1));
        servicio.Activos.Should().BeEmpty();
    }

    [Fact]
    public void Mostrar_ConMasDelMaximo_DescartaElMasViejo()
    {
        var (servicio, reloj) = Crear();

        servicio.Mostrar("uno");
        servicio.Mostrar("dos");
        servicio.Mostrar("tres");
        servicio.Mostrar("cuatro");

        servicio.Activos.Select(a => a.Texto).Should().Equal("dos", "tres", "cuatro");
        reloj.TemporizadoresVivos.Should().Be(AvisoFlotanteService.MaximoVisibles);
    }

    [Fact]
    public void Cerrar_AvisoActivo_LoQuitaYLiberaSuTemporizador()
    {
        var (servicio, reloj) = Crear();
        servicio.Mostrar("Guardado");
        var aviso = servicio.Activos.Single();

        servicio.Cerrar(aviso);

        servicio.Activos.Should().BeEmpty();
        reloj.TemporizadoresVivos.Should().Be(0);
    }

    [Fact]
    public void Cerrar_AvisoYaOculto_NoHaceNada()
    {
        var (servicio, reloj) = Crear();
        servicio.Mostrar("Guardado");
        var aviso = servicio.Activos.Single();
        reloj.Avanzar(TimeSpan.FromSeconds(5));

        var accion = () => servicio.Cerrar(aviso);

        accion.Should().NotThrow();
        servicio.Activos.Should().BeEmpty();
    }

    [Fact]
    public void Cerrar_ConDosAvisosIguales_QuitaSoloElIndicado()
    {
        var (servicio, _) = Crear();
        servicio.Mostrar("Guardado");
        servicio.Mostrar("Guardado");
        var primero = servicio.Activos[0];
        var segundo = servicio.Activos[1];

        servicio.Cerrar(primero);

        servicio.Activos.Should().ContainSingle().Which.Should().BeSameAs(segundo);
    }

    [Fact]
    public void Mostrar_AlVencerElTiempo_LaBajaVuelveAlHiloDeLaUi()
    {
        var reloj = new RelojManual();
        var pasosEnHiloDeUi = 0;
        var servicio = new AvisoFlotanteService(reloj, accion =>
        {
            pasosEnHiloDeUi++;
            accion();
        });
        servicio.Mostrar("Guardado");
        pasosEnHiloDeUi = 0;

        reloj.Avanzar(TimeSpan.FromSeconds(5));

        pasosEnHiloDeUi.Should().BeGreaterThan(0);
        servicio.Activos.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Mostrar_ConTextoVacio_Lanza(string texto)
    {
        var (servicio, _) = Crear();

        var accion = () => servicio.Mostrar(texto);

        accion.Should().Throw<ArgumentException>();
        servicio.Activos.Should().BeEmpty();
    }

    [Fact]
    public void Mostrar_ConDuracionNoPositiva_Lanza()
    {
        var (servicio, _) = Crear();

        var accion = () => servicio.Mostrar("Guardado", duracion: TimeSpan.Zero);

        accion.Should().Throw<ArgumentOutOfRangeException>();
        servicio.Activos.Should().BeEmpty();
    }

    [Fact]
    public void Dispose_ConAvisosPendientes_LiberaLosTemporizadores()
    {
        var (servicio, reloj) = Crear();
        servicio.Mostrar("uno");
        servicio.Mostrar("dos");

        servicio.Dispose();

        reloj.TemporizadoresVivos.Should().Be(0);
    }
}
