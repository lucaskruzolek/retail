using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.UnitTests.Snapshots;
using Retail.App.ViewModels.Gastos;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class GastosViewModelTests : IDisposable
{
    private const int IdGerente = 1;

    private readonly IGastoService _gastoService = Substitute.For<IGastoService>();
    private readonly IGastoDialogService _dialogService = Substitute.For<IGastoDialogService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly GastosViewModel _sut;

    public GastosViewModelTests()
    {
        _sesion.IdUsuario.Returns(IdGerente);
        _gastoService.ListarAsync(Arg.Any<int>(), Arg.Any<FiltroGastosDto>(), Arg.Any<CancellationToken>())
            .Returns(DatosDeMuestraPaginas.Gastos());

        _sut = new GastosViewModel(
            _gastoService,
            _dialogService,
            _sesion,
            TimeProvider.System,
            NullLogger<GastosViewModel>.Instance);
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task CargarCommand_Exito_LlenaLaGrillaYMuestraElTotalEnPesos()
    {
        await _sut.CargarCommand.ExecuteAsync(null);

        _sut.Gastos.Should().HaveCount(6);
        _sut.TotalTexto.Should().Be("$ 329.250,00");
        _sut.EstaVacia.Should().BeFalse();
        _sut.IsBusy.Should().BeFalse();
        _sut.MensajeError.Should().BeNull();
    }

    [Fact]
    public async Task CargarCommand_ElPeriodoPorDefecto_VaDelPrimerDiaDelMesAHoy()
    {
        FiltroGastosDto? usado = null;
        _gastoService.ListarAsync(Arg.Any<int>(), Arg.Do<FiltroGastosDto>(f => usado = f), Arg.Any<CancellationToken>())
            .Returns(DatosDeMuestraPaginas.Gastos());

        await _sut.CargarCommand.ExecuteAsync(null);

        usado.Should().NotBeNull();
        usado!.Desde.Day.Should().Be(1);
        usado.Hasta.Should().BeOnOrAfter(usado.Desde);
        usado.Categoria.Should().BeNull();
    }

    [Fact]
    public async Task CategoriaFiltro_AlElegirUnaCategoria_ConsultaConEseFiltro()
    {
        await _sut.CargarCommand.ExecuteAsync(null);
        _gastoService.ClearReceivedCalls();

        _sut.CategoriaFiltro = _sut.Categorias.Single(c => c.Valor == CategoriaGastoEnum.Alquiler);
        await _sut.CargarCommand.ExecuteAsync(null);

        await _gastoService.Received().ListarAsync(
            IdGerente,
            Arg.Is<FiltroGastosDto>(f => f.Categoria == CategoriaGastoEnum.Alquiler),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CargarCommand_SinGastos_MarcaLaListaComoVaciaYElTotalEnCero()
    {
        _gastoService.ListarAsync(Arg.Any<int>(), Arg.Any<FiltroGastosDto>(), Arg.Any<CancellationToken>())
            .Returns(new ListadoGastosDto { Filas = [], Total = 0m });

        await _sut.CargarCommand.ExecuteAsync(null);

        _sut.EstaVacia.Should().BeTrue();
        _sut.TotalTexto.Should().Be("$ 0,00");
    }

    [Fact]
    public async Task CargarCommand_ElServicioFalla_MuestraUnMensajeSinFiltrarElDetalleTecnico()
    {
        _gastoService.ListarAsync(Arg.Any<int>(), Arg.Any<FiltroGastosDto>(), Arg.Any<CancellationToken>())
            .Returns<ListadoGastosDto>(_ => throw new InvalidOperationException("detalle interno"));

        await _sut.CargarCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Be("No se pudo cargar la lista de gastos.");
    }

    [Fact]
    public async Task NuevoCommand_CuandoSeGuarda_RecargaYAvisa()
    {
        _dialogService.AbrirFormularioNuevoAsync().Returns(true);

        await _sut.NuevoCommand.ExecuteAsync(null);

        await _gastoService.Received(1).ListarAsync(IdGerente, Arg.Any<FiltroGastosDto>(), Arg.Any<CancellationToken>());
        _sut.MensajeEstado.Should().Be("Gasto registrado.");
    }

    [Fact]
    public async Task NuevoCommand_CuandoSeCancela_NoRecarga()
    {
        _dialogService.AbrirFormularioNuevoAsync().Returns(false);

        await _sut.NuevoCommand.ExecuteAsync(null);

        await _gastoService.DidNotReceiveWithAnyArgs().ListarAsync(default, default!, default);
        _sut.MensajeEstado.Should().BeNull();
    }

    [Fact]
    public async Task EditarCommand_SinSeleccion_PideElegirUnGasto()
    {
        await _sut.EditarCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Contain("Seleccione un gasto");
        await _dialogService.DidNotReceiveWithAnyArgs().AbrirFormularioEditarAsync(default!);
    }

    [Fact]
    public async Task EditarCommand_ConUnaFila_AbreElFormularioConSusDatosYRecarga()
    {
        await _sut.CargarCommand.ExecuteAsync(null);
        var fila = _sut.Gastos[0];
        _dialogService.AbrirFormularioEditarAsync(fila.Datos).Returns(true);

        await _sut.EditarCommand.ExecuteAsync(fila);

        await _dialogService.Received(1).AbrirFormularioEditarAsync(fila.Datos);
        _sut.MensajeEstado.Should().Be("Gasto corregido.");
    }

    [Fact]
    public async Task AnularCommand_ConfirmadoPorElUsuario_AnulaYRecarga()
    {
        await _sut.CargarCommand.ExecuteAsync(null);
        var fila = _sut.Gastos[0];
        _dialogService.ConfirmarAnulacionAsync(fila.Descripcion).Returns(true);

        await _sut.AnularCommand.ExecuteAsync(fila);

        await _gastoService.Received(1).AnularAsync(IdGerente, fila.IdGasto, Arg.Any<CancellationToken>());
        _sut.MensajeEstado.Should().Be("Gasto anulado.");
    }

    [Fact]
    public async Task AnularCommand_SiElUsuarioNoConfirma_NoAnula()
    {
        await _sut.CargarCommand.ExecuteAsync(null);
        var fila = _sut.Gastos[0];
        _dialogService.ConfirmarAnulacionAsync(Arg.Any<string>()).Returns(false);

        await _sut.AnularCommand.ExecuteAsync(fila);

        await _gastoService.DidNotReceiveWithAnyArgs().AnularAsync(default, default, default);
    }

    [Fact]
    public async Task AnularCommand_ElServicioRechazaLaOperacion_MuestraSuMensaje()
    {
        await _sut.CargarCommand.ExecuteAsync(null);
        var fila = _sut.Gastos[0];
        _dialogService.ConfirmarAnulacionAsync(Arg.Any<string>()).Returns(true);
        _gastoService.AnularAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new DomainException("El gasto ya no existe."));

        await _sut.AnularCommand.ExecuteAsync(fila);

        _sut.MensajeError.Should().Be("El gasto ya no existe.");
    }

    [Fact]
    public async Task GastoFila_ConFacturaYRemito_FormateaComprobanteMontoYProveedor()
    {
        await _sut.CargarCommand.ExecuteAsync(null);

        var factura = _sut.Gastos.Single(g => g.IdGasto == 5);
        var remitoSinNumero = _sut.Gastos.Single(g => g.IdGasto == 4);

        factura.ComprobanteTexto.Should().Be("Factura 0001-00098231");
        factura.MontoTexto.Should().Be("$ 42.300,00");
        factura.CategoriaTexto.Should().Be("Insumos");
        factura.FechaTexto.Should().Be("14/12/2026");
        remitoSinNumero.ComprobanteTexto.Should().Be("Remito");
        remitoSinNumero.ProveedorTexto.Should().Be("-");
    }
}
