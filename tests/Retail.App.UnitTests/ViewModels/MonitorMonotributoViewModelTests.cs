using System.IO;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Navegacion;
using Retail.App.Services;
using Retail.App.UnitTests.Snapshots;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Reportes;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class MonitorMonotributoViewModelTests : IDisposable
{
    private const int IdActor = 5;
    private const string Ruta = @"C:\Reportes\Monotributo-2026-11-15.pdf";

    private readonly IMonitorMonotributoService _servicio = Substitute.For<IMonitorMonotributoService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IReporteDialogService _dialogos = Substitute.For<IReporteDialogService>();
    private readonly INavegacionSecciones _navegacion = Substitute.For<INavegacionSecciones>();
    private readonly MonitorMonotributoViewModel _sut;

    public MonitorMonotributoViewModelTests()
    {
        _sesion.IdUsuario.Returns(IdActor);
        _dialogos.ElegirArchivoDestino(Arg.Any<string>(), Arg.Any<FormatoExportacionEnum>()).Returns(Ruta);
        _dialogos.AbrirArchivoDestino(Ruta).Returns(_ => new MemoryStream());

        _sut = new MonitorMonotributoViewModel(_servicio, _sesion, _dialogos, _navegacion);
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    private void Devolver(SituacionMonotributoDto situacion)
    {
        _servicio.ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>()).Returns(situacion);
    }

    [Fact]
    public async Task CargarAsync_ConSituacionOk_MapeaLosBloques()
    {
        Devolver(DatosDeMuestraMonotributo.Ok());

        await _sut.CargarAsync();

        _sut.MostrarContenido.Should().BeTrue();
        _sut.MostrarSinPerfil.Should().BeFalse();
        _sut.CategoriaDeclaradaTexto.Should().Be("C");
        _sut.CategoriaCorrespondienteTexto.Should().Be("C");
        _sut.Ingresos12MesesTexto.Should().Be("$ 14.800.000");
        _sut.PorcentajeTexto.Should().Be("70,10 %");
        _sut.PorcentajeBarra.Should().BeApproximately(70.1, 0.1);
        _sut.PeriodoTexto.Should().Be("01/01/2026 al 31/12/2026");
        _sut.VencimientoTexto.Should().Be("Tenés tiempo hasta el 5 de febrero de 2027");
        _sut.Grafico.Series.Should().HaveCount(2, "las barras y la línea del tope mensual");
        _sut.HayTopeMensual.Should().BeTrue();
        _sut.MostrarCompras.Should().BeFalse();
        _sut.HaySobrePrecio.Should().BeFalse();
        _sut.EstaCargando.Should().BeFalse();
        _sut.TieneError.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_ConAlertas_MuestraComprasCoherenciaYArticulos()
    {
        Devolver(DatosDeMuestraMonotributo.RiesgoExclusionConAlertas());

        await _sut.CargarAsync();

        _sut.AlertaCoherencia.Should().BeTrue();
        _sut.MostrarCompras.Should().BeTrue();
        _sut.AlertaCompras.Should().BeTrue();
        _sut.HaySobrePrecio.Should().BeTrue();
        _sut.ArticulosSobrePrecio.Should().HaveCount(12);
        _sut.CantidadSobrePrecioTexto.Should().Contain("12 artículos");
        _sut.CategoriaCorrespondienteTexto.Should().Be("K");
    }

    [Fact]
    public async Task CargarAsync_ConHistoriaIncompleta_MuestraElAvisoConElMes()
    {
        Devolver(DatosDeMuestraMonotributo.AtencionConHistoriaIncompleta());

        await _sut.CargarAsync();

        _sut.MostrarHistoriaIncompleta.Should().BeTrue();
        _sut.TextoHistoriaIncompleta.Should().Contain("abril de 2026").And.Contain("pueden estar incompletos");
    }

    [Fact]
    public async Task CargarAsync_ConEscalaVieja_MuestraLaFranjaDeEscalaDesactualizada()
    {
        Devolver(DatosDeMuestraMonotributo.OkConEscalaVieja());

        await _sut.CargarAsync();

        _sut.MostrarEscalaDesactualizada.Should().BeTrue();
        _sut.TextoEscalaDesactualizada.Should().Contain("8 meses");
    }

    [Fact]
    public async Task CargarAsync_SinPerfil_MuestraLaFranjaInformativa()
    {
        Devolver(DatosDeMuestraMonotributo.Ok() with { TienePerfil = false, CategoriaDeclarada = null, TopeCategoriaDeclarada = 0m, PorcentajeDelTope = 0m });

        await _sut.CargarAsync();

        _sut.MostrarContenido.Should().BeTrue();
        _sut.MostrarSinPerfil.Should().BeTrue();
        _sut.HayTopeMensual.Should().BeFalse("sin categoría declarada no hay tope contra el cual dibujar la línea");
        _sut.CategoriaDeclaradaTexto.Should().Be("-");
        _sut.PorcentajeBarra.Should().Be(0);
    }

    [Fact]
    public async Task CargarAsync_NoAplica_MuestraSoloElMensajeYNoPermiteExportar()
    {
        Devolver(DatosDeMuestraMonotributo.NoAplica());

        await _sut.CargarAsync();

        _sut.MostrarNoAplica.Should().BeTrue();
        _sut.MostrarContenido.Should().BeFalse();
        _sut.ExportarPdfCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_SinEscala_MuestraElMensajeParaIrAAjustes()
    {
        Devolver(DatosDeMuestraMonotributo.SinEscala());

        await _sut.CargarAsync();

        _sut.MostrarSinEscala.Should().BeTrue();
        _sut.MostrarContenido.Should().BeFalse();
        _sut.MostrarNoAplica.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_ErrorInesperado_MuestraUnMensajeGenericoYNoCaeLaPantalla()
    {
        _servicio.ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("falló SQL"));

        await _sut.CargarAsync();

        _sut.TieneError.Should().BeTrue();
        _sut.MensajeError.Should().NotContain("falló SQL");
        _sut.MostrarContenido.Should().BeFalse();
        _sut.EstaCargando.Should().BeFalse();
    }

    [Fact]
    public async Task CargarAsync_YaConSituacion_NoVuelveAConsultar()
    {
        Devolver(DatosDeMuestraMonotributo.Ok());

        await _sut.CargarAsync();
        await _sut.CargarAsync();

        await _servicio.Received(1).ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarAsync_ConsultaDeNuevo()
    {
        Devolver(DatosDeMuestraMonotributo.Ok());
        await _sut.CargarAsync();

        await _sut.ActualizarAsync();

        await _servicio.Received(2).ObtenerSituacionAsync(IdActor, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(NivelAlertaMonotributoEnum.Ok, "En orden", SeveridadAvisoEnum.Exito)]
    [InlineData(NivelAlertaMonotributoEnum.Atencion, "Atención", SeveridadAvisoEnum.Advertencia)]
    [InlineData(NivelAlertaMonotributoEnum.SuperaCategoria, "Supera tu categoría", SeveridadAvisoEnum.Peligro)]
    [InlineData(NivelAlertaMonotributoEnum.RiesgoExclusion, "Riesgo de exclusión", SeveridadAvisoEnum.Peligro)]
    [InlineData(NivelAlertaMonotributoEnum.Excluido, "Excluido del régimen", SeveridadAvisoEnum.Peligro)]
    public async Task CargarAsync_SegunElNivel_PresentaTituloExplicacionYSeveridad(
        NivelAlertaMonotributoEnum nivel, string titulo, SeveridadAvisoEnum severidad)
    {
        Devolver(DatosDeMuestraMonotributo.Ok() with { Nivel = nivel });

        await _sut.CargarAsync();

        _sut.NivelTitulo.Should().Be(titulo);
        _sut.NivelExplicacion.Should().NotBeNullOrWhiteSpace();
        _sut.NivelMensaje.Should().StartWith(titulo);
        _sut.NivelSeveridad.Should().Be(severidad);
    }

    [Fact]
    public async Task ExportarPdfAsync_ConRutaElegida_LlamaAlServicioConLaSituacionYElActor()
    {
        var situacion = DatosDeMuestraMonotributo.Ok();
        Devolver(situacion);
        await _sut.CargarAsync();

        await _sut.ExportarPdfAsync();

        _dialogos.Received(1).ElegirArchivoDestino("Monotributo-2026-11-15", FormatoExportacionEnum.Pdf);
        await _servicio.Received(1).ExportarPdfAsync(IdActor, situacion, Arg.Any<Stream>(), Arg.Any<CancellationToken>());
        _dialogos.Received(1).MostrarExito(Arg.Is<string>(m => m.Contains(Ruta)));
    }

    [Fact]
    public async Task ExportarPdfAsync_SiSeCancelaElDialogo_NoExporta()
    {
        Devolver(DatosDeMuestraMonotributo.Ok());
        await _sut.CargarAsync();
        _dialogos.ElegirArchivoDestino(Arg.Any<string>(), Arg.Any<FormatoExportacionEnum>()).Returns((string?)null);

        await _sut.ExportarPdfAsync();

        await _servicio.DidNotReceive().ExportarPdfAsync(Arg.Any<int>(), Arg.Any<SituacionMonotributoDto>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>());
        _dialogos.DidNotReceive().AbrirArchivoDestino(Arg.Any<string>());
    }

    [Fact]
    public async Task ExportarPdfAsync_ConFalloDeEscrituraYSinReintento_BorraElArchivoParcial()
    {
        Devolver(DatosDeMuestraMonotributo.Ok());
        await _sut.CargarAsync();
        _servicio.ExportarPdfAsync(IdActor, Arg.Any<SituacionMonotributoDto>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new IOException("disco lleno"));
        _dialogos.ConfirmarReintento(Arg.Any<string>()).Returns(false);

        await _sut.ExportarPdfAsync();

        _dialogos.Received(1).EliminarArchivoParcial(Ruta);
        _sut.EstaExportando.Should().BeFalse();
    }

    [Fact]
    public async Task ExportarPdfCommand_CanExecute_SoloConSituacionQueAplica()
    {
        _sut.ExportarPdfCommand.CanExecute(null).Should().BeFalse("todavía no hay situación");

        Devolver(DatosDeMuestraMonotributo.Ok());
        await _sut.CargarAsync();

        _sut.ExportarPdfCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void IrAAjustes_Navega_AlaPaginaAjustes()
    {
        _sut.IrAAjustes();

        _navegacion.Received(1).IrA("ajustes");
    }

    // ---------- Compras y facturación (MM-27) ----------

    private ComprasFacturacionViewModel CrearComparacion(IComprasFacturacionService servicio)
    {
        servicio.ObtenerAsync(IdActor, Arg.Any<FiltroComprasFacturacionDto>(), Arg.Any<CancellationToken>())
            .Returns(DatosDeMuestraMonotributo.ComprasFacturacion());

        return new ComprasFacturacionViewModel(servicio, Substitute.For<IExportacionReportesService>(), _sesion, _dialogos);
    }

    [Fact]
    public async Task CargarAsync_ConContenido_CalculaLaComparacionDeComprasUnaSolaVez()
    {
        Devolver(DatosDeMuestraMonotributo.Ok());
        var servicioComparacion = Substitute.For<IComprasFacturacionService>();
        using var monitor = new MonitorMonotributoViewModel(
            _servicio, _sesion, _dialogos, _navegacion, comprasFacturacion: CrearComparacion(servicioComparacion));

        await monitor.CargarAsync();
        await monitor.ActualizarAsync();

        monitor.ComprasFacturacion!.TieneResultado.Should().BeTrue();
        await servicioComparacion.Received(1).ObtenerAsync(IdActor, Arg.Any<FiltroComprasFacturacionDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CargarAsync_EmisorQueNoAplica_NoCalculaLaComparacion()
    {
        Devolver(DatosDeMuestraMonotributo.NoAplica());
        var servicioComparacion = Substitute.For<IComprasFacturacionService>();
        using var monitor = new MonitorMonotributoViewModel(
            _servicio, _sesion, _dialogos, _navegacion, comprasFacturacion: CrearComparacion(servicioComparacion));

        await monitor.CargarAsync();

        await servicioComparacion.DidNotReceiveWithAnyArgs().ObtenerAsync(default, default!, default);
    }
}
