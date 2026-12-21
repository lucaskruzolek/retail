using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using NSubstitute;
using Retail.App.Services;
using Retail.App.ViewModels.Gastos;
using Retail.Application.DTOs.Gastos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class GastoFormViewModelTests
{
    private const int IdGerente = 1;

    private readonly IGastoService _gastoService = Substitute.For<IGastoService>();
    private readonly IProveedorService _proveedorService = Substitute.For<IProveedorService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly GastoFormViewModel _sut;

    public GastoFormViewModelTests()
    {
        _sesion.IdUsuario.Returns(IdGerente);
        _sut = new GastoFormViewModel(_gastoService, _proveedorService, _sesion);
        _sut.ConfigurarAlta();
    }

    private void CompletarDatosValidos()
    {
        _sut.Descripcion = "Luz de noviembre";
        _sut.Monto = 15000m;
        _sut.Categoria = _sut.Categorias.Single(c => c.Valor == CategoriaGastoEnum.ServiciosPublicos);
        _sut.NumeroComprobante = "0001-00000123";
    }

    [Fact]
    public void ConfigurarAlta_ArrancaConFacturaSinProveedorYTituloDeAlta()
    {
        _sut.EsModoEdicion.Should().BeFalse();
        _sut.TituloVentana.Should().Be("Nuevo gasto");
        _sut.TipoComprobante.Should().Be(Compra.TipoFactura);
        _sut.NumeroObligatorio.Should().BeTrue();
        _sut.Proveedor.IdProveedor.Should().BeNull();
        _sut.Proveedor.Texto.Should().Be(GastoFormViewModel.SinProveedor);
    }

    [Fact]
    public void TipoComprobante_AlElegirRemito_YaNoExigeNumero()
    {
        _sut.TipoComprobante = Compra.TipoRemito;

        _sut.NumeroObligatorio.Should().BeFalse();
    }

    [Fact]
    public async Task CargarProveedoresAsync_AgregaLosProveedoresDetrasDeSinProveedor()
    {
        _proveedorService.ListarProveedoresAsync(Arg.Any<CancellationToken>()).Returns(new List<ProveedorDto>
        {
            new() { IdProveedor = 2, RazonSocial = "Papelera Sur", Cuit = "30-22222222-2" },
            new() { IdProveedor = 1, RazonSocial = "Edenor S.A.", Cuit = "30-11111111-1" }
        });

        await _sut.CargarProveedoresAsync();

        _sut.Proveedores.Select(p => p.Texto).Should().Equal(GastoFormViewModel.SinProveedor, "Edenor S.A.", "Papelera Sur");
    }

    [Fact]
    public async Task CargarProveedoresAsync_SiFalla_DejaSoloSinProveedorYAvisa()
    {
        _proveedorService.ListarProveedoresAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<ProveedorDto>>(_ => throw new InvalidOperationException());

        await _sut.CargarProveedoresAsync();

        _sut.Proveedores.Should().ContainSingle();
        _sut.TieneError.Should().BeTrue();
    }

    [Fact]
    public void ConfigurarEdicion_CargaLosDatosDelGasto()
    {
        _sut.ConfigurarEdicion(new GastoDto
        {
            IdGasto = 9,
            FechaEmision = new DateTime(2026, 12, 14, 3, 0, 0),
            Monto = 42300m,
            Categoria = CategoriaGastoEnum.Insumos,
            Descripcion = "Tinta",
            TipoComprobante = Compra.TipoRemito,
            NumeroComprobante = "R-1"
        });

        _sut.EsModoEdicion.Should().BeTrue();
        _sut.TituloVentana.Should().Be("Corregir gasto");
        _sut.FechaEmision.Should().Be(new DateTime(2026, 12, 14));
        _sut.Monto.Should().Be(42300m);
        _sut.Categoria.Valor.Should().Be(CategoriaGastoEnum.Insumos);
        _sut.TipoComprobante.Should().Be(Compra.TipoRemito);
        _sut.NumeroComprobante.Should().Be("R-1");
    }

    [Fact]
    public async Task GuardarCommand_EnAlta_RegistraElGastoConLosDatosDelFormulario()
    {
        CompletarDatosValidos();

        await _sut.GuardarCommand.ExecuteAsync(null);

        await _gastoService.Received(1).RegistrarAsync(
            IdGerente,
            Arg.Is<DatosGastoDto>(d =>
                d.Descripcion == "Luz de noviembre"
                && d.Monto == 15000m
                && d.Categoria == CategoriaGastoEnum.ServiciosPublicos
                && d.TipoComprobante == Compra.TipoFactura
                && d.NumeroComprobante == "0001-00000123"
                && d.IdProveedor == null),
            Arg.Any<CancellationToken>());
        _sut.DialogResult.Should().BeTrue();
        _sut.TieneError.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCommand_EnEdicion_CorrigeElGastoExistente()
    {
        _sut.ConfigurarEdicion(new GastoDto
        {
            IdGasto = 9,
            FechaEmision = new DateTime(2026, 12, 14),
            Monto = 100m,
            Categoria = CategoriaGastoEnum.Otros,
            Descripcion = "Varios",
            TipoComprobante = Compra.TipoRemito,
            NumeroComprobante = string.Empty
        });

        await _sut.GuardarCommand.ExecuteAsync(null);

        await _gastoService.Received(1).CorregirAsync(IdGerente, 9, Arg.Any<DatosGastoDto>(), Arg.Any<CancellationToken>());
        await _gastoService.DidNotReceiveWithAnyArgs().RegistrarAsync(default, default!, default);
    }

    [Fact]
    public async Task GuardarCommand_ConErroresDeValidacion_MuestraTodosLosMensajesYNoCierra()
    {
        _gastoService.RegistrarAsync(Arg.Any<int>(), Arg.Any<DatosGastoDto>(), Arg.Any<CancellationToken>())
            .Returns<GastoDto>(_ => throw new ValidationException(
            [
                new ValidationFailure("Monto", "El monto debe ser mayor a cero."),
                new ValidationFailure("Descripcion", "La descripción es obligatoria.")
            ]));

        await _sut.GuardarCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Contain("El monto debe ser mayor a cero.").And.Contain("La descripción es obligatoria.");
        _sut.DialogResult.Should().BeFalse();
        _sut.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCommand_ElDominioRechaza_MuestraSuMensaje()
    {
        CompletarDatosValidos();
        _gastoService.RegistrarAsync(Arg.Any<int>(), Arg.Any<DatosGastoDto>(), Arg.Any<CancellationToken>())
            .Returns<GastoDto>(_ => throw new DomainException("Ese comprobante ya fue registrado como gasto para este proveedor."));

        await _sut.GuardarCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Contain("ya fue registrado");
        _sut.DialogResult.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCommand_SinSesion_NoLlamaAlServicio()
    {
        _sesion.IdUsuario.Returns((int?)null);
        CompletarDatosValidos();

        await _sut.GuardarCommand.ExecuteAsync(null);

        _sut.TieneError.Should().BeTrue();
        await _gastoService.DidNotReceiveWithAnyArgs().RegistrarAsync(default, default!, default);
    }
}
