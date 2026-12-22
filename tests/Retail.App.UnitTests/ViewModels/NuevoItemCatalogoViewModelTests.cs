using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.ViewModels.Proveedores;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class NuevoItemCatalogoViewModelTests
{
    private static readonly ProveedorDto Proveedor = new()
    {
        IdProveedor = 5,
        RazonSocial = "Distribuidora Sur",
        Cuit = "30-55555555-5"
    };

    private readonly IProveedorService _servicio = Substitute.For<IProveedorService>();
    private readonly IMarcaService _marcas = Substitute.For<IMarcaService>();

    public NuevoItemCatalogoViewModelTests()
    {
        // Por defecto el comercio no tiene marcas: cada test agrega las que necesita.
        _marcas.ListarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new List<MarcaDto>());
    }

    private NuevoItemCatalogoViewModel CrearViewModel(params ValorDelProveedorDto[] valores)
    {
        _servicio.ListarValoresDeClasificacionAsync(5, Arg.Any<CancellationToken>())
            .Returns(valores.ToList());
        return Construir();
    }

    private NuevoItemCatalogoViewModel Construir()
    {
        return new NuevoItemCatalogoViewModel(_servicio, _marcas, NullLogger<NuevoItemCatalogoViewModel>.Instance);
    }

    private void ConMarcasDelComercio()
    {
        _marcas.ListarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new List<MarcaDto>
        {
            new() { IdMarca = 20, NombreMarca = "Faber-Castell" },
            new() { IdMarca = 21, NombreMarca = "Rivadavia" }
        });
    }

    private static NuevoItemCatalogoViewModel Completar(NuevoItemCatalogoViewModel vm)
    {
        vm.Codigo = " COD-1 ";
        vm.Descripcion = "Resma A4";
        vm.Costo = 1500.5m;
        vm.CodigoBarras = "7790001000011";
        vm.Marca = "Rivadavia";
        return vm;
    }

    private static ValorDelProveedorDto MarcaDelProveedor(string texto)
    {
        return new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = texto, CantidadDeItems = 1 };
    }

    [Fact]
    public async Task InicializarAsync_ConAmbasFuentes_CombinaLasMarcasSinRepetirIgnorandoMayusculas()
    {
        // Arrange: las categorías que traiga el catálogo del proveedor no se ofrecen como marcas.
        ConMarcasDelComercio();
        var vm = CrearViewModel(
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Categoria, Rubro = "Oficina", Texto = "Resmas", CantidadDeItems = 1 },
            MarcaDelProveedor("rivadavia"),
            MarcaDelProveedor("Ledesma"),
            MarcaDelProveedor(" "));

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert: el nombre del comercio va primero y gana sobre la variante del proveedor.
        vm.TituloVentana.Should().Be("Nuevo ítem — Distribuidora Sur");
        vm.MarcasSugeridas.Should().Equal("Faber-Castell", "Ledesma", "Rivadavia");
    }

    [Fact]
    public async Task InicializarAsync_CuandoFallaUnaFuente_SugiereLasDeLaOtra()
    {
        // Arrange
        ConMarcasDelComercio();
        _servicio.ListarValoresDeClasificacionAsync(5, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<ValorDelProveedorDto>>(new InvalidOperationException("sin base")));
        var vm = Construir();

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert: el diálogo sigue usable con lo que sí se pudo cargar.
        vm.MarcasSugeridas.Should().Equal("Faber-Castell", "Rivadavia");
    }

    [Theory]
    [InlineData("", "Resma", 10)]
    [InlineData("COD", "", 10)]
    [InlineData("COD", "Resma", null)]
    [InlineData("COD", "Resma", 0)]
    public async Task GuardarCommand_ConDatosObligatoriosIncompletos_NoSePuedeEjecutar(string codigo, string descripcion, int? costo)
    {
        // Arrange
        var vm = CrearViewModel();
        await vm.InicializarAsync(Proveedor);
        vm.Codigo = codigo;
        vm.Descripcion = descripcion;
        vm.Costo = costo;

        // Act & Assert
        vm.GuardarCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCommand_ConDatosCompletos_ArmaElDtoYGuarda()
    {
        // Arrange
        var vm = Completar(CrearViewModel());
        await vm.InicializarAsync(Proveedor);
        var creado = new CatalogoProveedorDto
        {
            Id = 9,
            IdProveedor = 5,
            CodigoProveedor = "COD-1",
            DescripcionProveedor = "Resma A4",
            CostoReposicion = 1500.5m
        };
        _servicio.CrearItemCatalogoAsync(Arg.Any<CrearItemCatalogoDto>(), Arg.Any<CancellationToken>()).Returns(creado);

        // Act
        vm.GuardarCommand.CanExecute(null).Should().BeTrue();
        await vm.GuardarCommand.ExecuteAsync(null);

        // Assert
        await _servicio.Received(1).CrearItemCatalogoAsync(
            Arg.Is<CrearItemCatalogoDto>(d =>
                d.IdProveedor == 5
                && d.CodigoProveedor == "COD-1"
                && d.Descripcion == "Resma A4"
                && d.CostoReposicion == 1500.5m
                && d.CodigoBarras == "7790001000011"
                && d.MarcaProveedor == "Rivadavia"),
            Arg.Any<CancellationToken>());
        vm.ItemCreado.Should().Be(creado);
        vm.DialogResult.Should().BeTrue();
        vm.TieneError.Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCommand_CuandoHayDomainException_MuestraElMensajeYNoCierra()
    {
        // Arrange
        var vm = Completar(CrearViewModel());
        await vm.InicializarAsync(Proveedor);
        _servicio.CrearItemCatalogoAsync(Arg.Any<CrearItemCatalogoDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<CatalogoProveedorDto>(new DomainException("Ya existe un ítem con el código 'COD-1'.")));

        // Act
        await vm.GuardarCommand.ExecuteAsync(null);

        // Assert
        vm.MensajeError.Should().Contain("Ya existe un ítem");
        vm.TieneError.Should().BeTrue();
        vm.DialogResult.Should().BeFalse();
        vm.ItemCreado.Should().BeNull();
        vm.GuardarCommand.CanExecute(null).Should().BeTrue("el botón se rehabilita para corregir y reintentar");
    }

    [Fact]
    public async Task GuardarCommand_CuandoHayValidationException_MuestraTodosLosMensajes()
    {
        // Arrange
        var vm = Completar(CrearViewModel());
        await vm.InicializarAsync(Proveedor);
        var errores = new[] { new ValidationFailure("Codigo", "Código inválido."), new ValidationFailure("Costo", "Costo inválido.") };
        _servicio.CrearItemCatalogoAsync(Arg.Any<CrearItemCatalogoDto>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<CatalogoProveedorDto>(new ValidationException(errores)));

        // Act
        await vm.GuardarCommand.ExecuteAsync(null);

        // Assert
        vm.MensajeError.Should().Contain("Código inválido.").And.Contain("Costo inválido.");
        vm.DialogResult.Should().BeFalse();
    }

    [Fact]
    public void CancelarCommand_SinVentana_DejaElResultadoEnFalso()
    {
        // Arrange
        var vm = CrearViewModel();

        // Act
        vm.CancelarCommand.Execute(null);

        // Assert
        vm.DialogResult.Should().BeFalse();
        vm.ItemCreado.Should().BeNull();
    }
}
