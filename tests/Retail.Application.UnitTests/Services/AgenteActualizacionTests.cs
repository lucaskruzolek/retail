using System.Linq.Expressions;
using System.Text.Json;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.DTOs.Sesiones;
using Retail.Application.DTOs.Sistema;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class AgenteActualizacionTests
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    private const string Migracion = "20261128153000_AgregarCondicionIva";
    private const string MotivoEnCurso = "Aplicando la actualización a la versión 1.3.0";
    private const string RutaZip = @"C:\Retail POS\descargas\1.3.0.zip";
    private static readonly DateTimeOffset Ahora = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly VersionProducto V110 = VersionProducto.Parse("1.1.0");
    private static readonly VersionProducto V120 = VersionProducto.Parse("1.2.0");
    private static readonly VersionProducto V130 = VersionProducto.Parse("1.3.0");
    private static readonly string Sha = new('a', 64);

    private readonly List<RegistroActualizacion> _historial = [];
    private readonly IRepository<RegistroActualizacion> _registros = Substitute.For<IRepository<RegistroActualizacion>>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IFuenteActualizaciones _fuente = Substitute.For<IFuenteActualizaciones>();
    private readonly IVerificadorFirma _verificador = Substitute.For<IVerificadorFirma>();
    private readonly IInstaladorVersiones _instalador = Substitute.For<IInstaladorVersiones>();
    private readonly IEsquemaBaseDatos _esquema = Substitute.For<IEsquemaBaseDatos>();
    private readonly ISesionesActivas _sesiones = Substitute.For<ISesionesActivas>();
    private readonly IEquipoServidor _equipo = Substitute.For<IEquipoServidor>();
    private readonly IRestauracionPreMigracion _restauracion = Substitute.For<IRestauracionPreMigracion>();
    private readonly RelojQueAvanzaAlEsperar _reloj = new();
    private PoliticaActualizaciones _politica = new("estable", true, "1.0.0");

    public AgenteActualizacionTests()
    {
        _verificador.EsValida(Arg.Any<byte[]>(), Arg.Any<byte[]>()).Returns(true);
        _instalador.ObtenerVersionActiva().Returns(V120);
        _instalador.ObtenerVersionAnterior().Returns(V110);
        _instalador.ObtenerRutaDescarga(Arg.Any<VersionProducto>()).Returns(RutaZip);
        _instalador.EjecutarCliAsync(Arg.Any<VersionProducto>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(0);
        _fuente.DescargarPaqueteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<long, Task>?>(), Arg.Any<CancellationToken>())
            .Returns(new DescargaPaqueteDto(Sha, 1000));
        _sesiones.ContarSesionesVigentesExceptoAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(0);
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>())
            .Returns(new EstadoMantenimientoDto { AhoraServidorUtc = Ahora.UtcDateTime });
        _esquema.MigracionAplicadaAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        EsServidor(true);
        PublicarManifiesto("1.3.0");

        _registros.FindAsync(Arg.Any<Expression<Func<RegistroActualizacion, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => _historial.Where(ci.Arg<Expression<Func<RegistroActualizacion, bool>>>().Compile()).ToList());
        _registros.AddAsync(Arg.Any<RegistroActualizacion>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var registro = ci.Arg<RegistroActualizacion>();
                registro.Id = _historial.Count + 1;
                _historial.Add(registro);
                return registro;
            });
    }

    private AgenteActualizacion CrearSut()
    {
        var lector = new LectorManifiesto(_fuente, _verificador, new ManifiestoActualizacionValidator());
        return new AgenteActualizacion(
            _registros, _unitOfWork, lector, _fuente, _instalador, _esquema, _sesiones, _equipo, _restauracion, _politica, _reloj, _reloj.EsperarAsync);
    }

    /// <summary>Reloj que solo avanza cuando el agente espera: los plazos se prueban sin esperar de verdad.</summary>
    private sealed class RelojQueAvanzaAlEsperar : TimeProvider
    {
        private DateTimeOffset _ahora = Ahora;

        public Action<DateTimeOffset>? AlAvanzar { get; set; }

        public override DateTimeOffset GetUtcNow() => _ahora;

        public Task EsperarAsync(TimeSpan espera, CancellationToken cancellationToken)
        {
            _ahora += espera;
            AlAvanzar?.Invoke(_ahora);
            return Task.CompletedTask;
        }
    }

    private void SesionesAbiertas(Func<int> cantidad) =>
        _sesiones.ContarSesionesVigentesExceptoAsync(0, Arg.Any<CancellationToken>()).Returns(_ => cantidad());

    private void EsServidor(bool esServidor) =>
        _equipo.ObtenerAsync(Arg.Any<CancellationToken>())
            .Returns(new InformacionServidorDto { EsEstaPc = esServidor, NombreEquipoServidor = "SERVIDOR" });

    private void PublicarManifiesto(string version, string? ultimaMigracion = Migracion)
    {
        var manifiesto = new ManifiestoActualizacionDto
        {
            Version = version,
            Publicado = Ahora,
            Paquete = $"paquetes/{version}/Retail-POS-win-x64.zip",
            Sha256 = Sha,
            TamanoBytes = 1000,
            UltimaMigracion = ultimaMigracion
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifiesto, OpcionesJson);
        _fuente.ObtenerManifiestoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ManifiestoFirmadoDto(bytes, [1]));
    }

    private RegistroActualizacion AgregarAprobada(DateTime? fechaProgramada = null)
    {
        var programada = fechaProgramada ?? Ahora.UtcDateTime;
        var registro = RegistroActualizacion.Aprobar(V130, programada, 1, "gerente", programada.AddDays(-1));
        registro.Id = _historial.Count + 1;
        _historial.Add(registro);
        return registro;
    }

    /// <summary>Un Gerente eligió "Actualizar ahora" hace <paramref name="antiguedad"/>.</summary>
    private void AvisoInmediato(TimeSpan antiguedad = default) =>
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime - antiguedad,
            Motivo = MotivoEnCurso
        });

    private void LaDescargaInforma(params long[] bytes) =>
        _fuente.DescargarPaqueteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<long, Task>?>(), Arg.Any<CancellationToken>())
            .Returns(async ci =>
            {
                foreach (var cantidad in bytes)
                {
                    await ci.Arg<Func<long, Task>>()(cantidad);
                }

                return new DescargaPaqueteDto(Sha, 1000);
            });

    private void FallaElCli(VersionProducto version, string argumentos) =>
        _instalador.EjecutarCliAsync(version, argumentos, Arg.Any<CancellationToken>()).Returns(1);

    // ───────────────────── Comunes ─────────────────────

    [Fact]
    public async Task EjecutarAsync_NoConfigurada_DevuelveNoConfiguradaSinTocarNada()
    {
        _politica = _politica with { Habilitada = false };

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.NoConfigurada);
        await _fuente.DidNotReceiveWithAnyArgs().ObtenerManifiestoAsync(default!, default);
    }

    [Fact]
    public async Task EjecutarAsync_InstalacionSinFormatoDeCarpetas_Falla()
    {
        _instalador.ObtenerVersionActiva().Returns((VersionProducto?)null);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("convertir-instalacion.ps1");
    }

    [Fact]
    public async Task EjecutarAsync_FirmaInvalida_FallaConElMensajeDeLaExcepcion()
    {
        _verificador.EsValida(Arg.Any<byte[]>(), Arg.Any<byte[]>()).Returns(false);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("firma");
        await _instalador.DidNotReceiveWithAnyArgs().InstalarAsync(default!, default!, default);
    }

    [Fact]
    public async Task EjecutarAsync_SinRed_Posterga()
    {
        _fuente.ObtenerManifiestoAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin conexión"));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        resultado.Mensaje.Should().Contain("No se pudo consultar el servidor de actualizaciones");
    }

    [Theory]
    [InlineData("1.2.0")]
    [InlineData("1.1.0")]
    public async Task EjecutarAsync_VersionIgualOMenorALaInstalada_SinNovedades(string version)
    {
        PublicarManifiesto(version);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.SinNovedades);
        await _fuente.DidNotReceiveWithAnyArgs().DescargarPaqueteAsync(default!, default!, default, default);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    // ───────────────────── Servidor ─────────────────────

    [Fact]
    public async Task EjecutarAsync_ServidorSinAprobacionEnEstable_PostergaEsperandoAlGerente()
    {
        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        resultado.Mensaje.Should().Contain("Esperando la aprobación de un Gerente");
        _historial.Should().BeEmpty();
    }

    [Fact]
    public async Task EjecutarAsync_ServidorEnPiloto_AutoApruebaYAplica()
    {
        _politica = _politica with { Canal = "Piloto" };

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        _historial.Should().ContainSingle();
        _historial[0].NombreUsuarioAprobo.Should().Be(RegistroActualizacion.NombreSistema);
        _historial[0].Estado.Should().Be(EstadoActualizacionEnum.Aplicada);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorEnPilotoConVersionFallidaPrevia_NoReintenta()
    {
        _politica = _politica with { Canal = "piloto" };
        var previa = AgregarAprobada();
        previa.RegistrarFallo("falló antes", Ahora.UtcDateTime);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        _historial.Should().ContainSingle();
        await _fuente.DidNotReceiveWithAnyArgs().DescargarPaqueteAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorConAprobacionProgramadaAFuturo_Posterga()
    {
        AgregarAprobada(Ahora.UtcDateTime.AddHours(6));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        resultado.Mensaje.Should().Contain("2026-12-03 18:00");
        await _instalador.Received(1).InstalarAsync(V130, RutaZip, Arg.Any<CancellationToken>());
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
        await _sesiones.DidNotReceiveWithAnyArgs().CerrarTodasAsync(default);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorProgramadaAFuturoYaPreparada_NoVuelveADescargar()
    {
        AgregarAprobada(Ahora.UtcDateTime.AddHours(6));
        _instalador.EstaInstalada(V130).Returns(true);

        await CrearSut().EjecutarAsync();

        await _fuente.DidNotReceiveWithAnyArgs().DescargarPaqueteAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorProgramadaAFuturoSinRed_PostergaSinRegistrarFallo()
    {
        var registro = AgregarAprobada(Ahora.UtcDateTime.AddHours(6));
        _fuente.DescargarPaqueteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<long, Task>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("sin conexión"));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        registro.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorProgramadaEnMinutos_EsperaLaHoraYAplica()
    {
        AgregarAprobada(Ahora.UtcDateTime.AddMinutes(5));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        _reloj.GetUtcNow().Should().Be(Ahora.AddMinutes(5));
    }

    [Fact]
    public async Task EjecutarAsync_ServidorCanceladaMientrasEspera_NoCierraNadaNiAplica()
    {
        var registro = AgregarAprobada(Ahora.UtcDateTime.AddMinutes(5));
        _reloj.AlAvanzar = ahora =>
        {
            if (registro.Estado == EstadoActualizacionEnum.Aprobada && ahora >= Ahora.AddMinutes(2))
            {
                registro.Cancelar(ahora.UtcDateTime);
            }
        };

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        resultado.Mensaje.Should().Contain("Se canceló");
        await _sesiones.DidNotReceiveWithAnyArgs().CerrarTodasAsync(default);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorConSesionesQueNoSeCierran_VencidaLaGraciaLasCierraYAplica()
    {
        AgregarAprobada();
        SesionesAbiertas(() => 2);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        _reloj.GetUtcNow().Should().Be(Ahora + ParametrosActualizacion.GraciaCierreForzado);
        Received.InOrder(() =>
        {
            _sesiones.ProgramarMantenimientoAsync(0, $"{MotivoEnCurso} · 75 % · Cerrando las sesiones que quedan", 1, Arg.Any<CancellationToken>());
            _sesiones.CerrarTodasAsync(Arg.Any<CancellationToken>());
            _instalador.EjecutarCliAsync(V130, "migrar", Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task EjecutarAsync_ServidorConSesionesQueSeCierranSolas_AplicaSinAgotarLaGracia()
    {
        AgregarAprobada();
        SesionesAbiertas(() => _reloj.GetUtcNow() < Ahora.AddSeconds(10) ? 2 : 0);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        _reloj.GetUtcNow().Should().Be(Ahora.AddSeconds(10));
    }

    [Fact]
    public async Task EjecutarAsync_ServidorQueEstuvoApagadoALaHora_VuelveAAvisarAntesDeCerrar()
    {
        AgregarAprobada(Ahora.UtcDateTime.AddHours(-10));
        SesionesAbiertas(() => 1);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        await _sesiones.Received(1).ProgramarMantenimientoAsync(
            5, "Actualización a la versión 1.3.0", 1, Arg.Any<CancellationToken>());
        _reloj.GetUtcNow().Should().Be(
            Ahora + ParametrosActualizacion.MargenConTerminales + ParametrosActualizacion.GraciaCierreForzado);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorConActualizarAhora_InformaCadaPasoEnElAviso()
    {
        AgregarAprobada();
        AvisoInmediato();
        LaDescargaInforma(500, 501, 1000);
        var informados = new List<string>();
        await _sesiones.ProgramarMantenimientoAsync(0, Arg.Do<string>(informados.Add), 1, Arg.Any<CancellationToken>());
        informados.Clear();

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        informados.Should().OnlyContain(m => m.StartsWith(MotivoEnCurso + " · "));
        informados.Select(m => ProgresoActualizacionDto.Interpretar(m[(MotivoEnCurso.Length + 3)..])!.Porcentaje)
            .Should().Equal(0, 0, 30, 60, 60, 65, 70, 75, 80, 90);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorConActualizarAhoraYSesionesAbiertas_NoVuelveAAvisarYCierraVencidaLaGracia()
    {
        AgregarAprobada();
        AvisoInmediato();
        SesionesAbiertas(() => 1);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        _reloj.GetUtcNow().Should().Be(Ahora + ParametrosActualizacion.GraciaCierreForzado);
        await _sesiones.DidNotReceive().ProgramarMantenimientoAsync(
            Arg.Is<int>(m => m > 0), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EjecutarAsync_ServidorQueTomaTardeUnActualizarAhora_AvisaAntesDeCerrarALosQueVolvieronAEntrar()
    {
        AgregarAprobada(Ahora.UtcDateTime.AddMinutes(-20));
        AvisoInmediato(TimeSpan.FromMinutes(20));
        SesionesAbiertas(() => 1);

        await CrearSut().EjecutarAsync();

        await _sesiones.Received(1).ProgramarMantenimientoAsync(
            5, "Actualización a la versión 1.3.0", 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EjecutarAsync_ServidorNoPuedeInformarElProgreso_ActualizaIgual()
    {
        AgregarAprobada();
        AvisoInmediato();
        _sesiones.ProgramarMantenimientoAsync(
                Arg.Any<int>(), Arg.Is<string?>(m => m != null && !m.Contains("75 %")), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Sin conexión"));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
    }

    [Fact]
    public async Task EjecutarAsync_Terminal_InformaSuProgresoYLoBorraAlTerminar()
    {
        EsServidor(false);
        LaDescargaInforma(500);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        Received.InOrder(() =>
        {
            _instalador.InformarProgreso(Arg.Is<string>(t => t.StartsWith("30 % · Descargando")));
            _instalador.InformarProgreso("90 % · Activando la versión nueva");
            _instalador.InformarProgreso(null);
        });
        await _sesiones.DidNotReceiveWithAnyArgs().ProgramarMantenimientoAsync(default, default, default, default);
    }

    [Fact]
    public async Task EjecutarAsync_PilotoConSesionesAbiertas_PostergaSinCerrarANadie()
    {
        _politica = _politica with { Canal = "piloto" };
        SesionesAbiertas(() => 2);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        resultado.Mensaje.Should().Contain("2 sesiones abiertas");
        await _sesiones.DidNotReceiveWithAnyArgs().CerrarTodasAsync(default);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_PilotoConIngresoJustoAntesDeAplicar_LevantaElAvisoYPosterga()
    {
        _politica = _politica with { Canal = "piloto" };
        var consultas = 0;
        SesionesAbiertas(() => consultas++ == 0 ? 0 : 1);
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime,
            Motivo = "Aplicando la actualización a la versión 1.3.0"
        });

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        await _sesiones.Received(1).CancelarMantenimientoAsync(Arg.Any<CancellationToken>());
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EjecutarAsync_ServidorConPaqueteAlterado_FallaYRegistraElFallo(bool alteraElHash)
    {
        var registro = AgregarAprobada();
        _fuente.DescargarPaqueteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<long, Task>?>(), Arg.Any<CancellationToken>())
            .Returns(alteraElHash ? new DescargaPaqueteDto(new string('b', 64), 1000) : new DescargaPaqueteDto(Sha, 999));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        await _instalador.DidNotReceiveWithAnyArgs().InstalarAsync(default!, default!, default);
        await _unitOfWork.Received().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EjecutarAsync_ServidorHashEnMayusculas_LoAcepta()
    {
        AgregarAprobada();
        _fuente.DescargarPaqueteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<long, Task>?>(), Arg.Any<CancellationToken>())
            .Returns(new DescargaPaqueteDto(Sha.ToUpperInvariant(), 1000));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorFallaLaPruebaDeHumo_FallaSinMigrarNiActivar()
    {
        var registro = AgregarAprobada();
        FallaElCli(V130, "version");

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        await _instalador.DidNotReceive().EjecutarCliAsync(V130, "migrar", Arg.Any<CancellationToken>());
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorFallaMigrar_RestauraLaBaseYNoMueveElEnlace()
    {
        var registro = AgregarAprobada();
        _restauracion.RestaurarAsync(Ahora.UtcDateTime, Arg.Any<CancellationToken>()).Returns(true);
        FallaElCli(V130, "migrar");

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("Se restauró la base al momento previo");
        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorSinMigracionNueva_NoEjecutaMigrar()
    {
        PublicarManifiesto("1.3.0", ultimaMigracion: null);
        AgregarAprobada();

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        await _instalador.DidNotReceive().EjecutarCliAsync(V130, "migrar", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EjecutarAsync_ServidorFallaEstado_VuelveAtrasElEnlaceYDespuesRestauraLaBase()
    {
        var registro = AgregarAprobada();
        FallaElCli(V130, "estado");
        _restauracion.RestaurarAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            registro.Estado.Should().Be(EstadoActualizacionEnum.Aprobada, "el fallo se escribe en la base ya restaurada");
            return true;
        });

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("Se restauró la base al momento previo");
        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
        Received.InOrder(() =>
        {
            _instalador.Activar(V130);
            _instalador.Activar(V120);
            _restauracion.RestaurarAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
            _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task EjecutarAsync_ServidorFallaSinCopiaPrevia_InformaQueLaBaseNoSeModifico()
    {
        AgregarAprobada();
        FallaElCli(V130, "migrar");

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("La base no se modificó");
    }

    [Fact]
    public async Task EjecutarAsync_ServidorNoPuedeRestaurar_RegistraElFalloConElProcedimientoManual()
    {
        var registro = AgregarAprobada();
        FallaElCli(V130, "migrar");
        _restauracion.RestaurarAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new IOException("disco lleno"));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Mensaje.Should().Contain("disco lleno").And.Contain("restore-retail.ps1");
        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorExcepcionDespuesDeActivar_ReactivaLaAnteriorYRestaura()
    {
        AgregarAprobada();
        _instalador.When(i => i.Activar(V130)).Do(_ => _instalador.ObtenerVersionActiva().Returns(V130));
        _instalador.EjecutarCliAsync(V130, "estado", Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("sin acceso"));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        _instalador.Received(1).Activar(V120);
        await _restauracion.Received(1).RestaurarAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EjecutarAsync_ServidorExcepcionInesperada_RegistraLaFallaEnLugarDePropagarla()
    {
        var registro = AgregarAprobada();
        _instalador.InstalarAsync(Arg.Any<VersionProducto>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new IOException("disco lleno"));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("disco lleno");
        registro.Estado.Should().Be(EstadoActualizacionEnum.Fallida);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorCancelacion_SePropagaYElRegistroSigueAprobado()
    {
        var registro = AgregarAprobada();
        _instalador.InstalarAsync(Arg.Any<VersionProducto>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        var accion = () => CrearSut().EjecutarAsync();

        await accion.Should().ThrowAsync<OperationCanceledException>();
        registro.Estado.Should().Be(EstadoActualizacionEnum.Aprobada);
    }

    [Fact]
    public async Task EjecutarAsync_ServidorExito_AplicaLevantaElMantenimientoYPurga()
    {
        var registro = AgregarAprobada();
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime,
            Motivo = "Actualización a la versión 1.3.0"
        });

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        resultado.Version.Should().Be("1.3.0");
        registro.Estado.Should().Be(EstadoActualizacionEnum.Aplicada);
        registro.VersionAnterior.Should().Be("1.2.0");
        await _sesiones.Received(1).CancelarMantenimientoAsync(Arg.Any<CancellationToken>());
        _instalador.Received(1).PurgarVersiones(2);
        await _instalador.Received(1).InstalarAsync(V130, RutaZip, Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _instalador.EjecutarCliAsync(V130, "version", Arg.Any<CancellationToken>());
            _instalador.EjecutarCliAsync(V130, "migrar", Arg.Any<CancellationToken>());
            _instalador.Activar(V130);
            _instalador.EjecutarCliAsync(V130, "estado", Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task EjecutarAsync_ServidorExitoConMantenimientoDeOtroMotivo_NoLoCancela()
    {
        AgregarAprobada();
        _sesiones.ObtenerMantenimientoAsync(Arg.Any<CancellationToken>()).Returns(new EstadoMantenimientoDto
        {
            AhoraServidorUtc = Ahora.UtcDateTime,
            ProgramadoParaUtc = Ahora.UtcDateTime,
            Motivo = "Restauración"
        });

        await CrearSut().EjecutarAsync();

        await _sesiones.DidNotReceive().CancelarMantenimientoAsync(Arg.Any<CancellationToken>());
    }

    // ───────────────────── Terminal ─────────────────────

    [Fact]
    public async Task EjecutarAsync_TerminalConBaseSinMigrar_PostergaYDejaLaVersionPreparada()
    {
        EsServidor(false);
        _esquema.MigracionAplicadaAsync(Migracion, Arg.Any<CancellationToken>()).Returns(false);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        resultado.Mensaje.Should().Contain("Esperando que el servidor actualice la base");
        await _instalador.Received(1).InstalarAsync(V130, RutaZip, Arg.Any<CancellationToken>());
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_TerminalQueSeEstaCerrando_EsperaYActualiza()
    {
        EsServidor(false);
        _instalador.HayInstanciasEnEjecucion().Returns(_ => _reloj.GetUtcNow() < Ahora.AddSeconds(5));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        _reloj.GetUtcNow().Should().Be(Ahora.AddSeconds(5));
    }

    [Fact]
    public async Task EjecutarAsync_TerminalConAppAbierta_Posterga()
    {
        EsServidor(false);
        _instalador.HayInstanciasEnEjecucion().Returns(true);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_TerminalExito_InstalaActivaYPurgaSinTocarLaBase()
    {
        EsServidor(false);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        resultado.Version.Should().Be("1.3.0");
        _instalador.Received(1).Activar(V130);
        _instalador.Received(1).PurgarVersiones(2);
        await _instalador.DidNotReceive().EjecutarCliAsync(V130, "migrar", Arg.Any<CancellationToken>());
        await _registros.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task EjecutarAsync_TerminalSinMigracionEnElManifiesto_NoConsultaLaBase()
    {
        EsServidor(false);
        PublicarManifiesto("1.3.0", ultimaMigracion: null);

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        await _esquema.DidNotReceiveWithAnyArgs().MigracionAplicadaAsync(default!, default);
    }

    [Fact]
    public async Task EjecutarAsync_TerminalConPaqueteAlterado_Falla()
    {
        EsServidor(false);
        _fuente.DescargarPaqueteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Func<long, Task>?>(), Arg.Any<CancellationToken>())
            .Returns(new DescargaPaqueteDto(new string('b', 64), 1000));

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task EjecutarAsync_TerminalFallaEstado_VuelveAtrasElEnlace()
    {
        EsServidor(false);
        FallaElCli(V130, "estado");

        var resultado = await CrearSut().EjecutarAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        Received.InOrder(() =>
        {
            _instalador.Activar(V130);
            _instalador.Activar(V120);
        });
        _instalador.DidNotReceive().PurgarVersiones(Arg.Any<int>());
    }

    // ───────────────────── Revertir ─────────────────────

    [Fact]
    public async Task RevertirAsync_SinFormatoDeCarpetas_Falla()
    {
        _instalador.ObtenerVersionActiva().Returns((VersionProducto?)null);

        var resultado = await CrearSut().RevertirAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
    }

    [Fact]
    public async Task RevertirAsync_SinVersionAnterior_Falla()
    {
        _instalador.ObtenerVersionAnterior().Returns((VersionProducto?)null);

        var resultado = await CrearSut().RevertirAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("No hay una versión anterior instalada");
    }

    [Fact]
    public async Task RevertirAsync_AppAbierta_Posterga()
    {
        _instalador.HayInstanciasEnEjecucion().Returns(true);

        var resultado = await CrearSut().RevertirAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Postergada);
        _instalador.DidNotReceiveWithAnyArgs().Activar(default!);
    }

    [Fact]
    public async Task RevertirAsync_AnteriorCompatible_ActivaYDevuelveLaVersionAnterior()
    {
        var resultado = await CrearSut().RevertirAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Aplicada);
        resultado.Version.Should().Be("1.1.0");
        _instalador.Received(1).Activar(V110);
    }

    [Fact]
    public async Task RevertirAsync_AnteriorIncompatibleConLaBase_VuelveALaActivaYFalla()
    {
        _instalador.EjecutarCliAsync(V110, "estado", Arg.Any<CancellationToken>()).Returns(2);

        var resultado = await CrearSut().RevertirAsync();

        resultado.Resultado.Should().Be(ResultadoActualizacion.Fallida);
        resultado.Mensaje.Should().Contain("no puede trabajar con la base actual");
        Received.InOrder(() =>
        {
            _instalador.Activar(V110);
            _instalador.Activar(V120);
        });
    }
}
