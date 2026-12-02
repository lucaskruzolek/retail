using System.IO;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.UnitTests.Snapshots;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Reportes;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.DTOs.Usuarios;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>Franja del monitor del monotributo en el tablero (IU-11, MM-19).</summary>
public class DashboardViewModelMonotributoTests
{
    private const int IdActor = 7;

    private readonly IMonitorMonotributoService _monitor = Substitute.For<IMonitorMonotributoService>();
    private readonly IReporteDialogService _dialogos = Substitute.For<IReporteDialogService>();
    private readonly IReporteService _reportes = Substitute.For<IReporteService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IInventarioService _inventario = Substitute.For<IInventarioService>();
    private readonly IUsuarioService _usuarios = Substitute.For<IUsuarioService>();

    public DashboardViewModelMonotributoTests()
    {
        _sesion.IdUsuario.Returns(IdActor);
        _sesion.EsGerente.Returns(true);
        _inventario.ListarCategoriasAsync(Arg.Any<CancellationToken>()).Returns(new List<CategoriaDto>());
        _inventario.ListarMarcasAsync(Arg.Any<CancellationToken>()).Returns(new List<MarcaDto>());
        _usuarios.ListarUsuariosAsync(IdActor, Arg.Any<CancellationToken>()).Returns(new List<UsuarioDto>());
        _reportes.ObtenerFechaMinimaAsync(IdActor, Arg.Any<CancellationToken>()).Returns(new DateOnly(2020, 1, 1));
        _reportes.ObtenerTableroAsync(IdActor, Arg.Any<FiltroPeriodoDto>(), Arg.Any<CancellationToken>())
            .Returns(new TableroDto
            {
                Filtro = new FiltroPeriodoDto { Desde = new DateOnly(2026, 11, 1), Hasta = new DateOnly(2026, 11, 15) },
                TotalVendido = new IndicadorDto { Valor = 1000m },
                CantidadVentas = new IndicadorDto { Valor = 3m },
                MargenBruto = new IndicadorDto { Valor = 300m }
            });
    }

    private DashboardViewModel Crear(bool conMonitor = true)
    {
        var monitorVm = conMonitor
            ? new MonitorMonotributoViewModel(_monitor, _sesion, _dialogos)
            : null;

        return new DashboardViewModel(
            _reportes,
            Substitute.For<IExportacionReportesService>(),
            _inventario,
            _usuarios,
            _sesion,
            _dialogos,
            TimeProvider.System,
            monitorMonotributo: conMonitor ? _monitor : null,
            monitor: monitorVm);
    }

    private static async Task SeleccionarMonotributoAsync(DashboardViewModel sut)
    {
        sut.ReporteSeleccionado = TipoReporteEnum.Monotributo;
        await sut.EsperarConsultaAutomaticaAsync();
    }

    private async Task<DashboardViewModel> CargarAsync(SituacionMonotributoDto situacion)
    {
        _monitor.ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>()).Returns(situacion);
        var sut = Crear();
        await sut.CargarAsync();
        await sut.EsperarAvisoMonotributoAsync();

        return sut;
    }

    [Fact]
    public async Task CargarAsync_ConNivelAtencion_MuestraLaFranjaConAdvertencia()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.AtencionConHistoriaIncompleta());

        sut.MostrarAvisoMonotributo.Should().BeTrue();
        sut.TextoAvisoMonotributo.Should().Contain("Atención");
        sut.SeveridadAvisoMonotributo.Should().Be(SeveridadAvisoEnum.Advertencia);
    }

    [Fact]
    public async Task CargarAsync_ConRiesgoDeExclusion_MuestraLaFranjaConPeligro()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.RiesgoExclusionConAlertas());

        sut.MostrarAvisoMonotributo.Should().BeTrue();
        sut.SeveridadAvisoMonotributo.Should().Be(SeveridadAvisoEnum.Peligro);
    }

    [Fact]
    public async Task CargarAsync_ConNivelOk_OcultaLaFranja()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.Ok());

        sut.MostrarAvisoMonotributo.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_ConNivelOkYEscalaVieja_MuestraLaFranjaDeLaEscala()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.OkConEscalaVieja());

        sut.MostrarAvisoMonotributo.Should().BeTrue();
        sut.TextoAvisoMonotributo.Should().Contain("escala").And.Contain("8 meses");
    }

    [Fact]
    public async Task CargarAsync_ConEmisorQueNoEsMonotributo_OcultaLaFranja()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.NoAplica());

        sut.MostrarAvisoMonotributo.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_SinServicioDelMonitor_OcultaLaFranjaYCargaElTablero()
    {
        using var sut = Crear(conMonitor: false);

        await sut.CargarAsync();
        await sut.EsperarAvisoMonotributoAsync();

        sut.MostrarAvisoMonotributo.Should().BeFalse();
        sut.MostrarTablero.Should().BeTrue();
    }

    [Fact]
    public async Task CargarAsync_SiElMonitorFalla_NoRompeElTableroNiMuestraError()
    {
        _monitor.ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("SQL caído"));
        using var sut = Crear();

        await sut.CargarAsync();
        await sut.EsperarAvisoMonotributoAsync();

        sut.MostrarAvisoMonotributo.Should().BeFalse();
        sut.TieneError.Should().BeFalse("el aviso falla en silencio");
        sut.MostrarTablero.Should().BeTrue();
    }

    [Fact]
    public async Task VerMonitorMonotributo_SeleccionaLaOpcionMonotributo()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.AtencionConHistoriaIncompleta());

        sut.VerMonitorMonotributoCommand.Execute(null);
        await sut.EsperarConsultaAutomaticaAsync();

        sut.ReporteSeleccionado.Should().Be(TipoReporteEnum.Monotributo);
    }

    [Fact]
    public async Task VerMonitorMonotributo_ConLaFranjaVisible_LaOcultaMientrasSeMuestraElMonitor()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.AtencionConHistoriaIncompleta());
        sut.MostrarFranjaMonotributo.Should().BeTrue();

        await SeleccionarMonotributoAsync(sut);

        sut.MostrarAvisoMonotributo.Should().BeTrue("el aviso sigue vigente");
        sut.MostrarFranjaMonotributo.Should().BeFalse("el panel ya muestra el nivel");

        sut.ReporteSeleccionado = TipoReporteEnum.Tablero;

        sut.MostrarFranjaMonotributo.Should().BeTrue();
    }

    [Fact]
    public async Task SeleccionarMonotributo_CargaElMonitorYNoConsultaLosOtrosReportes()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.Ok());
        _reportes.ClearReceivedCalls();

        await SeleccionarMonotributoAsync(sut);

        sut.Monotributo.Should().NotBeNull();
        sut.Monotributo!.TieneSituacion.Should().BeTrue();
        sut.Monotributo.MostrarContenido.Should().BeTrue();
        sut.MostrarMonotributo.Should().BeTrue();
        _reportes.ReceivedCalls().Should().BeEmpty("el monitor no consulta IReporteService");
        sut.EstaCargando.Should().BeFalse();
    }

    [Fact]
    public async Task SeleccionarMonotributo_OcultaTodaLaFilaDeFiltros()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.Ok());
        sut.MostrarFiltros.Should().BeTrue();
        sut.MostrarFechas.Should().BeTrue();

        await SeleccionarMonotributoAsync(sut);

        sut.MostrarFiltros.Should().BeFalse();
        sut.MostrarFechas.Should().BeFalse();
        sut.MostrarAgrupacion.Should().BeFalse();
        sut.MostrarCajero.Should().BeFalse();
        sut.MostrarCategoriaYMarca.Should().BeFalse();
        sut.MostrarRankingFiltros.Should().BeFalse();
        sut.MostrarAgruparPor.Should().BeFalse();
        sut.MostrarDias.Should().BeFalse();
    }

    [Fact]
    public async Task SeleccionarMonotributo_DeshabilitaExcelYHabilitaPdf()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.Ok());

        await SeleccionarMonotributoAsync(sut);

        sut.ExportarExcelCommand.CanExecute(null).Should().BeFalse();
        sut.TooltipExcel.Should().Be("El monitor del monotributo se exporta solo a PDF");
        sut.ExportarPdfCommand.CanExecute(null).Should().BeTrue();
        sut.PuedeExportarAhora.Should().BeTrue();
        sut.TooltipExportar.Should().BeNull();
    }

    [Fact]
    public async Task SeleccionarMonotributo_ConEmisorQueNoAplica_NoPermiteExportar()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.NoAplica());

        // La opción ya se ocultó al saberse que el emisor no es Monotributo; se fuerza para ver el estado del panel
        await SeleccionarMonotributoAsync(sut);

        sut.Monotributo!.MostrarNoAplica.Should().BeTrue();
        sut.ExportarPdfCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task ExportarPdf_ConElMonitorVisible_DelegaEnElMonitor()
    {
        _dialogos.ElegirArchivoDestino(Arg.Any<string>(), Arg.Any<FormatoExportacionEnum>()).Returns(@"C:\Reportes\Monotributo.pdf");
        _dialogos.AbrirArchivoDestino(@"C:\Reportes\Monotributo.pdf").Returns(_ => new MemoryStream());
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.Ok());
        await SeleccionarMonotributoAsync(sut);

        await sut.ExportarPdfCommand.ExecuteAsync(null);

        await _monitor.Received(1).ExportarPdfAsync(IdActor, Arg.Any<SituacionMonotributoDto>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>());
        _dialogos.Received(1).ElegirArchivoDestino(Arg.Is<string>(n => n.StartsWith("Monotributo-")), FormatoExportacionEnum.Pdf);
    }

    [Fact]
    public async Task OpcionMonotributo_ConEmisorQueNoAplica_SeOculta()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.NoAplica());

        sut.MostrarOpcionMonotributo.Should().BeFalse();
    }

    [Fact]
    public async Task OpcionMonotributo_ConEmisorMonotributista_Visible()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.Ok());

        sut.MostrarOpcionMonotributo.Should().BeTrue();
    }

    [Fact]
    public async Task OpcionMonotributo_SiLaConsultaFalla_SeMuestra()
    {
        _monitor.ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("SQL caído"));
        using var sut = Crear();

        await sut.CargarAsync();
        await sut.EsperarAvisoMonotributoAsync();

        sut.MostrarOpcionMonotributo.Should().BeTrue();
    }

    [Fact]
    public void OpcionMonotributo_SinMonitor_NoSeOfrece()
    {
        using var sut = Crear(conMonitor: false);

        sut.MostrarOpcionMonotributo.Should().BeFalse();
    }

    [Fact]
    public async Task OpcionMonotributo_SeleccionadaYLuegoOcultada_VuelveAlResumen()
    {
        // La consulta queda retenida hasta que se elige la opción: así el orden de los hechos no depende de los hilos
        var respuesta = new TaskCompletionSource<SituacionMonotributoDto>();
        _monitor.ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>()).Returns(_ => respuesta.Task);
        using var sut = Crear();
        await sut.CargarAsync();

        // Se elige antes de que termine la consulta del aviso, que después descubre que el emisor no es Monotributo
        sut.ReporteSeleccionado = TipoReporteEnum.Monotributo;
        respuesta.SetResult(DatosDeMuestraMonotributo.NoAplica());
        await sut.EsperarAvisoMonotributoAsync();

        sut.ReporteSeleccionado.Should().Be(TipoReporteEnum.Tablero);
    }
}
