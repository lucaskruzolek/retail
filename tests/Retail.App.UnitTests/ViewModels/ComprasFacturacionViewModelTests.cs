using System.IO;
using FluentAssertions;
using LiveChartsCore.SkiaSharpView;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.UnitTests.Snapshots;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Reportes;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>"Compras y facturación" (MM-27): parámetros, presentación, gráficos y exportación.</summary>
public class ComprasFacturacionViewModelTests : IDisposable
{
    private const int IdActor = 5;
    private const string Ruta = @"C:\Reportes\Compras-y-facturacion-2026-11-15.xlsx";

    private readonly IComprasFacturacionService _servicio = Substitute.For<IComprasFacturacionService>();
    private readonly IExportacionReportesService _exportacion = Substitute.For<IExportacionReportesService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IReporteDialogService _dialogos = Substitute.For<IReporteDialogService>();
    private readonly ComprasFacturacionViewModel _sut;

    public ComprasFacturacionViewModelTests()
    {
        _sesion.IdUsuario.Returns(IdActor);
        _dialogos.ElegirArchivoDestino(Arg.Any<string>(), Arg.Any<FormatoExportacionEnum>()).Returns(Ruta);
        _dialogos.AbrirArchivoDestino(Ruta).Returns(_ => new MemoryStream());

        // 15/11/2026 al mediodía, hora argentina.
        _sut = new ComprasFacturacionViewModel(_servicio, _exportacion, _sesion, _dialogos, new RelojFijo(new DateTimeOffset(2026, 11, 15, 15, 0, 0, TimeSpan.Zero)));
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    private void Devolver(ComprasFacturacionDto resultado)
    {
        _servicio.ObtenerAsync(IdActor, Arg.Any<FiltroComprasFacturacionDto>(), Arg.Any<CancellationToken>()).Returns(resultado);
    }

    [Fact]
    public void Constructor_PorDefecto_ProponeLosDoceMesesDeArcaPorMes()
    {
        _sut.Desde.Should().Be(new DateTime(2025, 12, 1));
        _sut.Hasta.Should().Be(new DateTime(2026, 11, 15));
        _sut.Agrupacion.Should().Be(AgrupacionTemporalEnum.Mes);
        _sut.Modo.Should().Be(ModoAcumulacionEnum.PorPeriodo);
        _sut.MesesVentana.Should().Be(12);
        _sut.Umbral.Should().Be("100");
        _sut.MostrarMesesVentana.Should().BeFalse();
    }

    [Fact]
    public void Modo_AlElegirVentanaMovil_PasaAAgruparPorMesYMuestraLosMeses()
    {
        _sut.Agrupacion = AgrupacionTemporalEnum.Semana;

        _sut.Modo = ModoAcumulacionEnum.VentanaMovil;

        _sut.Agrupacion.Should().Be(AgrupacionTemporalEnum.Mes);
        _sut.MostrarMesesVentana.Should().BeTrue();
    }

    [Fact]
    public async Task CalcularAsync_ConUmbralNoNumerico_MuestraErrorSinConsultar()
    {
        _sut.Umbral = "cien";

        await _sut.CalcularAsync();

        _sut.TieneError.Should().BeTrue();
        await _servicio.DidNotReceiveWithAnyArgs().ObtenerAsync(default, default!, default);
    }

    [Fact]
    public async Task CalcularAsync_ArmaElFiltroConLosParametrosElegidos()
    {
        Devolver(DatosDeMuestraMonotributo.ComprasFacturacion());
        _sut.Modo = ModoAcumulacionEnum.VentanaMovil;
        _sut.MesesVentana = 6;
        _sut.IncluirRemitos = true;
        _sut.Umbral = "87,5";

        await _sut.CalcularAsync();

        await _servicio.Received(1).ObtenerAsync(
            IdActor,
            Arg.Is<FiltroComprasFacturacionDto>(f =>
                f.Desde == new DateOnly(2025, 12, 1)
                && f.Hasta == new DateOnly(2026, 11, 15)
                && f.Agrupacion == AgrupacionTemporalEnum.Mes
                && f.Modo == ModoAcumulacionEnum.VentanaMovil
                && f.MesesVentana == 6
                && f.IncluirRemitos
                && f.UmbralPorcentaje == 87.5m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CalcularAsync_PorPeriodoMensual_PresentaTotalesFilasYBarras()
    {
        Devolver(DatosDeMuestraMonotributo.ComprasFacturacion());

        await _sut.CalcularAsync();

        _sut.TieneResultado.Should().BeTrue();
        _sut.Filas.Should().HaveCount(12);
        _sut.Filas.Count(f => f.EsAlerta).Should().Be(2, "febrero y noviembre superan el 100 %");
        _sut.Filas[^1].Parcial.Should().BeTrue();
        _sut.Filas[0].Periodo.Should().Be("diciembre 2025");
        _sut.TotalFacturadoTexto.Should().StartWith("$ ");
        _sut.GraficoImportes.Series.Should().HaveCount(2).And.AllBeOfType<ColumnSeries<double>>();
        _sut.GraficoRelacion.TieneDatos.Should().BeTrue();
        _sut.HayPeriodoParcial.Should().BeTrue();
        _sut.ResumenSeveridad.Should().Be(SeveridadAvisoEnum.Advertencia);
        _sut.MostrarRemitos.Should().BeFalse();
    }

    [Fact]
    public async Task CalcularAsync_ConAcumulado_DibujaLineasConElTramoDelPeriodoEnCurso()
    {
        var muestra = DatosDeMuestraMonotributo.ComprasFacturacion();
        Devolver(muestra with { Filtro = muestra.Filtro with { Modo = ModoAcumulacionEnum.Acumulado } });

        await _sut.CalcularAsync();

        // Dos líneas y, por cada una, el tramo punteado hacia noviembre (en curso).
        _sut.GraficoImportes.Series.Should().HaveCount(4).And.AllBeAssignableTo<LiveChartsCore.ISeries>();
        _sut.GraficoImportes.Series.OfType<ColumnSeries<double>>().Should().BeEmpty();
    }

    [Fact]
    public async Task CalcularAsync_ConTopeDeReferencia_LoMuestraConLaCategoria()
    {
        var muestra = DatosDeMuestraMonotributo.ComprasFacturacion();
        Devolver(muestra with { TopeCategoriaDeclarada = 24_670_494.31m });

        await _sut.CalcularAsync();

        _sut.HayTope.Should().BeTrue();
        _sut.TopeTexto.Should().Contain("(C)").And.Contain("$ 24.670.494");
    }

    [Fact]
    public async Task CalcularAsync_ConErrorDeAutorizacion_MuestraElMensaje()
    {
        _servicio.ObtenerAsync(IdActor, Arg.Any<FiltroComprasFacturacionDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperacionNoAutorizadaException("Solo un Gerente puede comparar las compras con la facturación."));

        await _sut.CalcularAsync();

        _sut.MensajeError.Should().Be("Solo un Gerente puede comparar las compras con la facturación.");
        _sut.TieneResultado.Should().BeFalse();
        _sut.EstaCargando.Should().BeFalse();
    }

    [Fact]
    public async Task ExportarExcelCommand_SinResultado_NoSePuedeEjecutar()
    {
        _sut.ExportarExcelCommand.CanExecute(null).Should().BeFalse();

        Devolver(DatosDeMuestraMonotributo.ComprasFacturacion());
        await _sut.CalcularAsync();

        _sut.ExportarExcelCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task ExportarExcelAsync_ConResultado_ExportaElMismoResultadoSinVolverAConsultar()
    {
        var muestra = DatosDeMuestraMonotributo.ComprasFacturacion();
        Devolver(muestra);
        await _sut.CalcularAsync();

        await _sut.ExportarExcelAsync();

        await _exportacion.Received(1).ExportarAsync(IdActor, muestra, FormatoExportacionEnum.Excel, Arg.Any<Stream>(), Arg.Any<CancellationToken>());
        await _servicio.Received(1).ObtenerAsync(IdActor, Arg.Any<FiltroComprasFacturacionDto>(), Arg.Any<CancellationToken>());
        _dialogos.Received(1).MostrarExito(Arg.Is<string>(m => m.Contains(Ruta)));
    }

    private sealed class RelojFijo : TimeProvider
    {
        private static readonly TimeZoneInfo s_argentina = TimeZoneInfo.CreateCustomTimeZone("AR-Test", TimeSpan.FromHours(-3), "AR", "AR");
        private readonly DateTimeOffset _ahoraUtc;

        public RelojFijo(DateTimeOffset ahoraUtc)
        {
            _ahoraUtc = ahoraUtc;
        }

        public override TimeZoneInfo LocalTimeZone => s_argentina;

        public override DateTimeOffset GetUtcNow() => _ahoraUtc;
    }
}
