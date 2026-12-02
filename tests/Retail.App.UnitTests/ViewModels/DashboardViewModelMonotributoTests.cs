using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Navegacion;
using Retail.App.Services;
using Retail.App.UnitTests.Snapshots;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Reportes;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.DTOs.Usuarios;
using Retail.Application.Interfaces.Services;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>Franja del monitor del monotributo en el tablero (IU-11, MM-19).</summary>
public class DashboardViewModelMonotributoTests
{
    private const int IdActor = 7;

    private readonly IMonitorMonotributoService _monitor = Substitute.For<IMonitorMonotributoService>();
    private readonly INavegacionSecciones _navegacion = Substitute.For<INavegacionSecciones>();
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
        return new DashboardViewModel(
            _reportes,
            Substitute.For<IExportacionReportesService>(),
            _inventario,
            _usuarios,
            _sesion,
            Substitute.For<IReporteDialogService>(),
            TimeProvider.System,
            monitorMonotributo: conMonitor ? _monitor : null,
            navegacion: _navegacion);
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
    public async Task VerMonitorMonotributo_Navega_AlaPaginaMonotributo()
    {
        using var sut = await CargarAsync(DatosDeMuestraMonotributo.AtencionConHistoriaIncompleta());

        sut.VerMonitorMonotributoCommand.Execute(null);

        _navegacion.Received(1).IrA("monotributo");
    }
}
