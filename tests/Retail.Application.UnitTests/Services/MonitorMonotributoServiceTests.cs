using FluentAssertions;
using NSubstitute;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Monitor del monotributo (Módulo 5.7, RF-35). El reloj marca el 15/10/2026 12:00 hora argentina, así que: los 12 meses
/// móviles son nov-2025 a oct-2026, los 24 del gráfico arrancan en nov-2024, el período de la próxima recategorización
/// es 01/01/2026 a 31/12/2026 (cierre 31/12, trámite hasta el 05/02/2027) y faltan 2 meses después de octubre. La escala
/// de prueba (ver <see cref="EscalaMonotributoDePrueba"/>) tiene tope 1.000 × n para la categoría de la posición n.
/// </summary>
public class MonitorMonotributoServiceTests
{
    private const int IdGerente = 1;
    private const int IdCajero = 2;
    private const string CuitValido = "20123456786";

    private static readonly DateOnly Hoy = new(2026, 10, 15);

    private readonly IMonotributoQueryService _consultas = Substitute.For<IMonotributoQueryService>();
    private readonly IRepository<ConfiguracionComercial> _configuraciones = Substitute.For<IRepository<ConfiguracionComercial>>();
    private readonly IRepository<Usuario> _usuarios = Substitute.For<IRepository<Usuario>>();
    private readonly IExportadorMonotributoPdf _exportadorPdf = Substitute.For<IExportadorMonotributoPdf>();
    private readonly MonitorMonotributoService _sut;

    public MonitorMonotributoServiceTests()
    {
        RegistrarUsuario(IdGerente, RolUsuarioEnum.Gerente);
        RegistrarUsuario(IdCajero, RolUsuarioEnum.Cajero);

        _sut = new MonitorMonotributoService(_consultas, _configuraciones, _usuarios, RelojDePrueba.EnQuinceDeOctubre(), _exportadorPdf);
    }

    private void RegistrarUsuario(int id, RolUsuarioEnum rol)
    {
        var nombre = rol == RolUsuarioEnum.Gerente ? "gerente" : "cajero";
        var email = rol == RolUsuarioEnum.Gerente ? "gerente@libreria.com" : null;
        var usuario = Usuario.Crear(nombre, "Juan", "Pérez", "hash", rol, email);
        usuario.Id = id;
        _usuarios.GetByIdAsync(id, false, Arg.Any<CancellationToken>()).Returns(usuario);
    }

    private ConfiguracionComercial ConfigurarMonotributo(char? categoria = null, decimal superficie = 0m, decimal energia = 0m, decimal alquileres = 0m)
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.Monotributo, CuitValido);
        if (categoria is char letra)
        {
            configuracion.CambiarPerfilMonotributo(letra, superficie, energia, alquileres);
        }

        _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, Arg.Any<CancellationToken>()).Returns(configuracion);
        return configuracion;
    }

    private EscalaMonotributo RegistrarEscala(DateOnly? vigenteDesde = null, decimal? porcentajeCompras = 80m)
    {
        var escala = EscalaMonotributoDePrueba.Crear(7, vigenteDesde ?? new DateOnly(2026, 8, 1), porcentajeCompras);
        _consultas.ObtenerEscalaVigenteAsync(Hoy, Arg.Any<CancellationToken>()).Returns(escala);
        return escala;
    }

    private void RegistrarIngresos(DateOnly? primeraFecha, params (int Anio, int Mes, decimal Importe)[] meses)
    {
        _consultas.IngresosFacturadosPorMesAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(meses.Select(m => new IngresoMensualFila(m.Anio, m.Mes, m.Importe)).ToList());
        _consultas.PrimeraFechaComprobanteAutorizadoAsync(Arg.Any<CancellationToken>()).Returns(primeraFecha);
    }

    // ---------- Autorización y bifurcaciones ----------

    [Fact]
    public async Task ObtenerSituacionAsync_PorUnNoGerente_LanzaOperacionNoAutorizadaSinConsultar()
    {
        var accion = () => _sut.ObtenerSituacionAsync(IdCajero);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _consultas.DidNotReceiveWithAnyArgs().ObtenerEscalaVigenteAsync(default, default);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConEmisorResponsableInscripto_NoAplicaYNoConsulta()
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.ResponsableInscripto, CuitValido);
        _configuraciones.GetByIdAsync(ConfiguracionComercial.IdUnico, Arg.Any<CancellationToken>()).Returns(configuracion);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.Aplica.Should().BeFalse();
        situacion.MotivoNoAplica.Should().NotBeNullOrWhiteSpace();
        situacion.Hoy.Should().Be(Hoy);
        await _consultas.DidNotReceiveWithAnyArgs().ObtenerEscalaVigenteAsync(default, default);
        await _consultas.DidNotReceiveWithAnyArgs().IngresosFacturadosPorMesAsync(default, default, default);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_SinFilaDeConfiguracion_NoAplica()
    {
        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.Aplica.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerSituacionAsync_SinEscalaVigente_DevuelveUnEstadoClaroSinCalcular()
    {
        ConfigurarMonotributo('C', 10m, 100m, 100m);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.Aplica.Should().BeTrue();
        situacion.HayEscala.Should().BeFalse();
        situacion.Escala.Should().BeNull();
        situacion.TienePerfil.Should().BeTrue();
        situacion.CategoriaDeclarada.Should().Be('C');
        situacion.IngresosMensuales.Should().BeEmpty();
        await _consultas.DidNotReceiveWithAnyArgs().IngresosFacturadosPorMesAsync(default, default, default);
    }

    // ---------- Escala desactualizada (MM-17) ----------

    [Theory]
    [InlineData(2026, 2, 1, true, 8)]
    [InlineData(2026, 4, 14, true, 6)]
    [InlineData(2026, 4, 15, false, 6)]
    [InlineData(2026, 8, 1, false, 2)]
    public async Task ObtenerSituacionAsync_SegunLaAntiguedadDeLaEscala_MarcaSiEstaDesactualizada(
        int anio, int mes, int dia, bool desactualizada, int meses)
    {
        ConfigurarMonotributo('A');
        RegistrarEscala(new DateOnly(anio, mes, dia));
        RegistrarIngresos(null);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.EscalaDesactualizada.Should().Be(desactualizada, "más de 6 meses desde VigenteDesde");
        situacion.MesesDeAntiguedadEscala.Should().Be(meses);
        situacion.Escala.Should().NotBeNull();
    }

    // ---------- Ingresos mensuales (MM-09, MM-10) ----------

    [Fact]
    public async Task ObtenerSituacionAsync_ConPocosMesesConDatos_DevuelveLos24MesesConCerosEnLosVacios()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 3, 10), (2026, 3, 100m), (2026, 10, 250.555m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.IngresosMensuales.Should().HaveCount(24);
        situacion.IngresosMensuales[0].Should().Be(new IngresoMensualDto(2024, 11, 0m));
        situacion.IngresosMensuales[23].Should().Be(new IngresoMensualDto(2026, 10, 250.56m));
        situacion.IngresosMensuales.Single(m => m is { Anio: 2026, Mes: 3 }).Facturado.Should().Be(100m);
        situacion.IngresosMensuales.Count(m => m.Facturado == 0m).Should().Be(22);
        situacion.Ingresos12Meses.Should().Be(350.56m);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_PidePorFechaComprobanteDesdeElMesDe23MesesAtrasHastaHoy()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(null);

        await _sut.ObtenerSituacionAsync(IdGerente);

        await _consultas.Received(1).IngresosFacturadosPorMesAsync(new DateOnly(2024, 11, 1), Hoy, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ObtenerSituacionAsync_LosIngresosDe12MesesNoIncluyenElMes13()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        // oct-2025 queda fuera de la ventana nov-2025 a oct-2026
        RegistrarIngresos(new DateOnly(2025, 10, 1), (2025, 10, 900m), (2025, 11, 100m), (2026, 10, 10m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.Ingresos12Meses.Should().Be(110m);
        situacion.Ventana12MesesDesde.Should().Be(new DateOnly(2025, 11, 1));
    }

    // ---------- Proyección (MM-11) ----------

    [Fact]
    public async Task ObtenerSituacionAsync_SinHistoria_ProyectaCero()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(null);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.AcumuladoPeriodo.Should().Be(0m);
        situacion.ProyeccionPeriodo.Should().Be(0m);
        situacion.PrimerMesConDatosFiscales.Should().BeNull();
        situacion.HistoriaIncompleta.Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConUnSoloMesCompleto_PromediaEseMes()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 9, 10), (2026, 9, 3_000m), (2026, 10, 500m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        // acumulado 3.500 + promedio 3.000 (solo septiembre) × 2 meses restantes
        situacion.AcumuladoPeriodo.Should().Be(3_500m);
        situacion.ProyeccionPeriodo.Should().Be(9_500m);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConDosMesesCompletos_PromediaLosDos()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 8, 1), (2026, 8, 1_000m), (2026, 9, 3_000m), (2026, 10, 500m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        // acumulado 4.500 + promedio 2.000 × 2
        situacion.AcumuladoPeriodo.Should().Be(4_500m);
        situacion.ProyeccionPeriodo.Should().Be(8_500m);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConTresMesesCompletos_PromediaLosTres()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 7, 1), (2026, 7, 3_000m), (2026, 8, 3_000m), (2026, 9, 3_000m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        // el mes en curso (octubre) no tiene comprobantes todavía y no promedia
        situacion.AcumuladoPeriodo.Should().Be(9_000m);
        situacion.ProyeccionPeriodo.Should().Be(15_000m);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConMasDeTresMeses_PromediaSoloLosTresUltimosCompletosYNoElMesEnCurso()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(
            new DateOnly(2025, 12, 5),
            (2025, 12, 5_000m),
            (2026, 1, 100m),
            (2026, 7, 600m),
            (2026, 8, 900m),
            (2026, 9, 1_200m),
            (2026, 10, 99_000m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        // El acumulado arranca en enero (dic-2025 es del período anterior) e incluye octubre: 100 + 600 + 900 + 1.200 + 99.000.
        // El promedio es de jul-sep = 900; el mes en curso (99.000) no entra en él.
        situacion.AcumuladoPeriodo.Should().Be(101_800m);
        situacion.ProyeccionPeriodo.Should().Be(101_800m + 900m * 2);
        situacion.Ingresos12Meses.Should().Be(106_800m, "los 12 meses móviles sí incluyen diciembre de 2025");
    }

    [Fact]
    public async Task ObtenerSituacionAsync_UnMesEnCeroDespuesDelPrimeroConDatos_CuentaComoDatoReal()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        // Con datos desde julio: agosto en cero es un mes real y baja el promedio de jul-ago-sep
        RegistrarIngresos(new DateOnly(2026, 7, 1), (2026, 7, 3_000m), (2026, 9, 3_000m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.ProyeccionPeriodo.Should().Be(6_000m + 2_000m * 2);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ExponeElPeriodoDeLaProximaRecategorizacion()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(null);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.CierreSemestre.Should().Be(new DateOnly(2026, 12, 31));
        situacion.VencimientoTramite.Should().Be(new DateOnly(2027, 2, 5));
        situacion.PeriodoDesde.Should().Be(new DateOnly(2026, 1, 1));
        situacion.PeriodoHasta.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public async Task ObtenerSituacionAsync_CategoriaProyectada_SeDeterminaConLaProyeccion()
    {
        ConfigurarMonotributo('A');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 9, 10), (2026, 9, 3_000m), (2026, 10, 500m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        // 12 meses: 3.500 → D; proyección 9.500 → J
        situacion.CategoriaCorrespondiente!.Letra.Should().Be('D');
        situacion.CategoriaProyectada!.Letra.Should().Be('J');
        situacion.CategoriaProyectada.Excluido.Should().BeFalse();
    }

    // ---------- Categoría, nivel y parámetros (MM-07, MM-15) ----------

    [Theory]
    [InlineData(1_500, 'B', NivelAlertaMonotributoEnum.Ok)]
    [InlineData(2_500, 'C', NivelAlertaMonotributoEnum.Atencion)]
    [InlineData(3_500, 'D', NivelAlertaMonotributoEnum.SuperaCategoria)]
    [InlineData(9_900.01, 'J', NivelAlertaMonotributoEnum.RiesgoExclusion)]
    public async Task ObtenerSituacionAsync_ConCategoriaDeclaradaC_DeterminaCategoriaYNivel(
        double ingresos, char letra, NivelAlertaMonotributoEnum nivel)
    {
        ConfigurarMonotributo('C', 5m, 50m, 100m);
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 10, 1), (2026, 10, (decimal)ingresos));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.CategoriaDeclarada.Should().Be('C');
        situacion.CategoriaCorrespondiente!.Letra.Should().Be(letra);
        situacion.CategoriaCorrespondiente.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Ingresos);
        situacion.Nivel.Should().Be(nivel);
        situacion.TopeCategoriaDeclarada.Should().Be(3_000m);
        situacion.TienePerfil.Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConIngresosSobreElTopeDeLaK_EsExcluido()
    {
        ConfigurarMonotributo('K');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 10, 1), (2026, 10, 11_000.01m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.Nivel.Should().Be(NivelAlertaMonotributoEnum.Excluido);
        situacion.CategoriaCorrespondiente!.Excluido.Should().BeTrue();
        situacion.CategoriaCorrespondiente.Letra.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConElPorcentajeDelTope_LoCalculaSobreLaCategoriaDeclarada()
    {
        ConfigurarMonotributo('C');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 10, 1), (2026, 10, 750m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.PorcentajeDelTope.Should().Be(25m);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConUnParametroFisicoQueSuperaALosIngresos_EseEsElLimitante()
    {
        // 100 m² exigen la J (10 × 10); los ingresos de 1.500 solo la B
        ConfigurarMonotributo('B', superficie: 100m);
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 10, 1), (2026, 10, 1_500m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.CategoriaCorrespondiente!.Letra.Should().Be('J');
        situacion.CategoriaCorrespondiente.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Superficie);
        situacion.Parametros.Should().HaveCount(4);
        situacion.Parametros.Single(p => p.EsLimitante).Parametro.Should().Be(ParametroMonotributoEnum.Superficie);
        situacion.Parametros.Single(p => p.Parametro == ParametroMonotributoEnum.Ingresos).CategoriaExigida.Should().Be('B');
        situacion.Parametros.Single(p => p.Parametro == ParametroMonotributoEnum.Superficie).CategoriaExigida.Should().Be('J');
        situacion.Parametros.Single(p => p.Parametro == ParametroMonotributoEnum.Superficie).Valor.Should().Be(100m);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConUnParametroQueSuperaLaK_ElParametroExcluyeYLaCategoriaEsExcluido()
    {
        ConfigurarMonotributo('K', alquileres: 6_000m);
        RegistrarEscala();
        RegistrarIngresos(null);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.CategoriaCorrespondiente!.Excluido.Should().BeTrue();
        var alquileres = situacion.Parametros.Single(p => p.Parametro == ParametroMonotributoEnum.Alquileres);
        alquileres.Excluye.Should().BeTrue();
        alquileres.CategoriaExigida.Should().BeNull();
        alquileres.EsLimitante.Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerSituacionAsync_SinPerfil_UsaCerosParaLosParametrosFisicosYMideContraLaK()
    {
        ConfigurarMonotributo();
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 10, 1), (2026, 10, 10_000m));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.TienePerfil.Should().BeFalse();
        situacion.CategoriaDeclarada.Should().BeNull();
        situacion.TopeCategoriaDeclarada.Should().Be(0m);
        situacion.PorcentajeDelTope.Should().Be(0m);
        situacion.CategoriaCorrespondiente!.Letra.Should().Be('J');
        situacion.Parametros.Where(p => p.Parametro != ParametroMonotributoEnum.Ingresos).Select(p => p.Valor).Should().AllBeEquivalentTo(0m);
        situacion.Nivel.Should().Be(NivelAlertaMonotributoEnum.RiesgoExclusion, "10.000 supera el 90 % del tope de la K (9.900)");
    }

    // ---------- Coherencia (MM-12, MM-22) ----------

    [Theory]
    [InlineData(3_000, true)]
    [InlineData(2_000.01, true)]
    [InlineData(2_000, false)]
    [InlineData(1_500, false)]
    public async Task ObtenerSituacionAsync_ComparaLosCobrosElectronicosConLoFacturado(double cobros, bool alerta)
    {
        ConfigurarMonotributo('C');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(2026, 10, 1), (2026, 10, 2_000m));
        _consultas.CobrosElectronicosAsync(Arg.Any<RangoUtcDto>(), Arg.Any<CancellationToken>()).Returns((decimal)cobros);
        _consultas.VendidoSinFacturarAsync(Arg.Any<RangoUtcDto>(), Arg.Any<CancellationToken>()).Returns(777m);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.CobrosElectronicos12Meses.Should().Be((decimal)cobros);
        situacion.VendidoSinFacturar12Meses.Should().Be(777m);
        situacion.AlertaCoherencia.Should().Be(alerta);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_ConsultaCobrosYVentasDeLos12MesesComoRangoUtcArgentino()
    {
        ConfigurarMonotributo('C');
        RegistrarEscala();
        RegistrarIngresos(null);

        await _sut.ObtenerSituacionAsync(IdGerente);

        // 01/11/2025 00:00 y 16/10/2026 00:00 en hora argentina (UTC-3)
        var esperado = new RangoUtcDto(new DateTime(2025, 11, 1, 3, 0, 0), new DateTime(2026, 10, 16, 3, 0, 0), -180);
        await _consultas.Received(1).CobrosElectronicosAsync(
            Arg.Is<RangoUtcDto>(r => r.DesdeUtc == esperado.DesdeUtc && r.HastaExclusivoUtc == esperado.HastaExclusivoUtc && r.DesfaseMinutos == -180),
            Arg.Any<CancellationToken>());
        await _consultas.Received(1).VendidoSinFacturarAsync(
            Arg.Is<RangoUtcDto>(r => r.DesdeUtc == esperado.DesdeUtc && r.HastaExclusivoUtc == esperado.HastaExclusivoUtc),
            Arg.Any<CancellationToken>());
    }

    // ---------- Compras (MM-14) ----------

    [Theory]
    [InlineData(9_000, true)]
    [InlineData(8_800, true)]
    [InlineData(8_799.99, false)]
    [InlineData(100, false)]
    public async Task ObtenerSituacionAsync_ConControlDeComprasActivo_ComparaContraElPorcentajeDelTopeDeLaK(double compras, bool alerta)
    {
        ConfigurarMonotributo('C');
        RegistrarEscala(porcentajeCompras: 80m);
        RegistrarIngresos(null);
        _consultas.ComprasAsync(new DateOnly(2025, 11, 1), Hoy, Arg.Any<CancellationToken>()).Returns((decimal)compras);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.ControlComprasActivo.Should().BeTrue();
        situacion.LimiteCompras.Should().Be(8_800m);
        situacion.Compras12Meses.Should().Be((decimal)compras);
        situacion.AlertaCompras.Should().Be(alerta);
    }

    [Fact]
    public async Task ObtenerSituacionAsync_SinPorcentajeDeCompras_NoActivaElControlNiConsultaLasCompras()
    {
        ConfigurarMonotributo('C');
        RegistrarEscala(porcentajeCompras: null);
        RegistrarIngresos(null);

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.ControlComprasActivo.Should().BeFalse();
        situacion.AlertaCompras.Should().BeFalse();
        situacion.LimiteCompras.Should().Be(0m);
        situacion.Compras12Meses.Should().Be(0m);
        await _consultas.DidNotReceiveWithAnyArgs().ComprasAsync(default, default, default);
    }

    // ---------- Precio máximo (MM-13) y historia (R-4) ----------

    [Fact]
    public async Task ObtenerSituacionAsync_PideLosArticulosSobreElPrecioMaximoDeLaEscalaConTopeDe50()
    {
        ConfigurarMonotributo('C');
        RegistrarEscala();
        RegistrarIngresos(null);
        var primeros = new List<ArticuloSobrePrecioMaximoDto> { new(5, "779", "Atlas", 6_000m) };
        _consultas.ArticulosSobrePrecioMaximoAsync(EscalaMonotributoDePrueba.PrecioUnitarioMaximo, 50, Arg.Any<CancellationToken>())
            .Returns((120, (IReadOnlyList<ArticuloSobrePrecioMaximoDto>)primeros));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.PrecioUnitarioMaximo.Should().Be(EscalaMonotributoDePrueba.PrecioUnitarioMaximo);
        situacion.CantidadArticulosSobrePrecioMaximo.Should().Be(120);
        situacion.ArticulosSobrePrecioMaximo.Should().Equal(primeros);
    }

    [Theory]
    [InlineData(2025, 10, 31, false)]
    [InlineData(2025, 11, 1, false)]
    [InlineData(2025, 11, 2, false)]
    [InlineData(2025, 12, 1, true)]
    [InlineData(2026, 10, 1, true)]
    public async Task ObtenerSituacionAsync_SegunElPrimerMesConComprobantes_MarcaLaHistoriaIncompleta(
        int anio, int mes, int dia, bool incompleta)
    {
        ConfigurarMonotributo('C');
        RegistrarEscala();
        RegistrarIngresos(new DateOnly(anio, mes, dia));

        var situacion = await _sut.ObtenerSituacionAsync(IdGerente);

        situacion.HistoriaIncompleta.Should().Be(incompleta);
        situacion.PrimerMesConDatosFiscales.Should().Be(new DateOnly(anio, mes, 1));
    }

    [Fact]
    public async Task ExportarPdfAsync_PorUnGerente_DelegaEnElExportadorConLaSituacionRecibida()
    {
        var situacion = new SituacionMonotributoDto { Hoy = Hoy, Aplica = true };
        using var destino = new MemoryStream();

        await _sut.ExportarPdfAsync(IdGerente, situacion, destino);

        await _exportadorPdf.Received(1).ExportarAsync(situacion, destino, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExportarPdfAsync_PorUnNoGerente_LanzaOperacionNoAutorizadaSinExportar()
    {
        var situacion = new SituacionMonotributoDto { Hoy = Hoy, Aplica = true };
        using var destino = new MemoryStream();

        var accion = () => _sut.ExportarPdfAsync(IdCajero, situacion, destino);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _exportadorPdf.DidNotReceive().ExportarAsync(Arg.Any<SituacionMonotributoDto>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>());
    }
}
