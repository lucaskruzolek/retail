using FluentAssertions;
using Retail.App.Services;
using Xunit;

namespace Retail.App.UnitTests.Services;

/// <summary>
/// Cuándo se cierra sola una terminal por una actualización aprobada (AU-20).
/// </summary>
public class VigiaActualizacionTests
{
    private const string Motivo = "Actualización a la versión 1.3.0";

    private readonly RelojManual _reloj = new();
    private readonly EstadoMantenimiento _estado;
    private readonly VigiaActualizacion _vigia;

    public VigiaActualizacionTests()
    {
        _estado = new EstadoMantenimiento(_reloj);
        _vigia = new VigiaActualizacion(_estado, _reloj);
    }

    private DateTime AhoraLocal => _reloj.GetLocalNow().DateTime;

    [Fact]
    public void Evaluar_SinMantenimiento_NoHaceNada()
    {
        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Nada);
    }

    [Fact]
    public void Evaluar_MantenimientoPorRestauracion_NuncaCierra()
    {
        _estado.Establecer(AhoraLocal.AddMinutes(-1), "Restauración de la base de datos");

        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Nada);
    }

    [Fact]
    public void Evaluar_ActualizacionEnCincoMinutos_AvisaEnElUltimoMinutoYCierraALaHora()
    {
        _estado.Establecer(AhoraLocal.AddMinutes(5), Motivo);
        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Nada);

        _reloj.Avanzar(TimeSpan.FromMinutes(4.5));
        var cuenta = _vigia.Evaluar();
        cuenta.Accion.Should().Be(AccionVigiaEnum.CuentaRegresiva);
        cuenta.Restante.Should().Be(TimeSpan.FromSeconds(30));

        _reloj.Avanzar(TimeSpan.FromSeconds(30));
        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Cerrar);
    }

    [Theory]
    [InlineData("Aplicando la actualización a la versión 1.3.0")]
    [InlineData("Aplicando la actualización a la versión 1.3.0 · 42 % · Descargando")]
    public void Evaluar_ActualizarAhora_CierraEnElMomentoSinCuentaRegresiva(string motivo)
    {
        _estado.Establecer(AhoraLocal, motivo);

        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Cerrar);
    }

    [Fact]
    public void Evaluar_ActualizarAhoraQueElServidorNuncaEmpezo_DejaTrabajar()
    {
        _estado.Establecer(AhoraLocal.AddMinutes(-7), "Aplicando la actualización a la versión 1.3.0");

        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Nada);
    }

    [Fact]
    public void Evaluar_AvisoQueLlegaTarde_DaIgualUnMinimoParaTerminar()
    {
        _estado.Establecer(AhoraLocal.AddSeconds(-20), Motivo);

        _vigia.Evaluar().Restante.Should().Be(TimeSpan.FromSeconds(30));

        _reloj.Avanzar(TimeSpan.FromSeconds(30));
        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Cerrar);
    }

    [Fact]
    public void Evaluar_ElLatidoRecalculaLaHoraConUnaDiferenciaMinima_NoAlargaElPlazo()
    {
        var programado = AhoraLocal.AddMinutes(1);
        _estado.Establecer(programado, Motivo);
        _vigia.Evaluar();

        _reloj.Avanzar(TimeSpan.FromSeconds(50));
        _estado.Establecer(programado.AddMilliseconds(80), Motivo);

        _vigia.Evaluar().Restante.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Evaluar_AvisoVencidoSinQueElServidorActualizara_NoCierra()
    {
        _estado.Establecer(AhoraLocal.AddMinutes(-31), Motivo);

        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Nada);
    }

    [Fact]
    public void Evaluar_CanceladaDuranteLaCuentaRegresiva_VuelveANoHacerNada()
    {
        _estado.Establecer(AhoraLocal.AddSeconds(40), Motivo);
        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.CuentaRegresiva);

        _estado.Limpiar();

        _vigia.Evaluar().Accion.Should().Be(AccionVigiaEnum.Nada);
    }

    private sealed class RelojManual : TimeProvider
    {
        private DateTimeOffset _ahora = new(2026, 12, 22, 20, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => _ahora;

        public void Avanzar(TimeSpan tiempo) => _ahora += tiempo;
    }
}
