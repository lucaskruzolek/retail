using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.ViewModels.Proveedores;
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

    private NuevoItemCatalogoViewModel CrearViewModel(params ValorDelProveedorDto[] valores)
    {
        _servicio.ListarValoresDeClasificacionAsync(5, Arg.Any<CancellationToken>())
            .Returns(valores.ToList());
        return new NuevoItemCatalogoViewModel(_servicio, NullLogger<NuevoItemCatalogoViewModel>.Instance);
    }

    private static NuevoItemCatalogoViewModel Completar(NuevoItemCatalogoViewModel vm)
    {
        vm.Codigo = " COD-1 ";
        vm.Descripcion = "Resma A4";
        vm.Costo = 1500.5m;
        vm.CodigoBarras = "7790001000011";
        vm.Rubro = "Papelería";
        vm.Categoria = "";
        vm.Marca = "Rivadavia";
        return vm;
    }

    private static ValorDelProveedorDto Categoria(string rubro, string categoria)
    {
        return new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Categoria, Rubro = rubro, Texto = categoria, CantidadDeItems = 1 };
    }

    [Fact]
    public async Task InicializarAsync_CargaSugerenciasDistintasYOrdenadas()
    {
        // Arrange
        var vm = CrearViewModel(
            Categoria("Papelería", "Lápices"),
            Categoria("papelería", "Cuadernos"),
            Categoria("Oficina", "Resmas"),
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = "Rivadavia", CantidadDeItems = 3 },
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = " ", CantidadDeItems = 1 });

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert
        vm.TituloVentana.Should().Be("Nuevo ítem — Distribuidora Sur");
        vm.RubrosSugeridos.Should().Equal("Oficina", "Papelería");
        vm.CategoriasSugeridas.Should().Equal("Cuadernos", "Lápices", "Resmas");
        vm.MarcasSugeridas.Should().Equal("Rivadavia");
    }

    [Fact]
    public async Task Rubro_CambiaLaListaYElComboVaciaElTexto_ConservaLaCategoriaEscrita()
    {
        // Arrange: el handler imita a un ComboBox editable de WPF, que vacía su Text al reemplazarse ItemsSource.
        var vm = CrearViewModel(
            Categoria("Papelería", "Cuadernos"),
            Categoria("Oficina", "Resmas"));
        await vm.InicializarAsync(Proveedor);
        vm.Rubro = "";
        vm.Categoria = "Cuadernos";
        var reemplazos = 0;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NuevoItemCatalogoViewModel.CategoriasSugeridas))
            {
                reemplazos++;
                vm.Categoria = string.Empty;
            }
        };

        // Act: se tipea el rubro letra por letra; solo al completarlo cambia la lista.
        foreach (var parcial in new[] { "P", "Pa", "Papelería" })
        {
            vm.Rubro = parcial;
        }

        // Assert
        reemplazos.Should().Be(1);
        vm.CategoriasSugeridas.Should().Equal("Cuadernos");
        vm.Categoria.Should().Be("Cuadernos");
    }

    [Fact]
    public async Task Rubro_CoincideConUnoConocido_FiltraLasCategoriasDeEseRubro()
    {
        // Arrange
        var vm = CrearViewModel(
            Categoria("Papelería", "Cuadernos"),
            Categoria("Papelería", "Lápices"),
            Categoria("Oficina", "Resmas"));
        await vm.InicializarAsync(Proveedor);

        // Act
        vm.Rubro = "PAPELERÍA";

        // Assert
        vm.CategoriasSugeridas.Should().Equal("Cuadernos", "Lápices");
    }

    [Fact]
    public async Task Rubro_NoCoincideConNingunoConocido_OfreceTodasLasCategorias()
    {
        // Arrange
        var vm = CrearViewModel(
            Categoria("Papelería", "Cuadernos"),
            Categoria("Oficina", "Resmas"));
        await vm.InicializarAsync(Proveedor);
        vm.Rubro = "Papelería";

        // Act
        vm.Rubro = "Rubro nuevo";

        // Assert
        vm.CategoriasSugeridas.Should().Equal("Cuadernos", "Resmas");
    }

    [Fact]
    public async Task InicializarAsync_CuandoElServicioFalla_DejaElDialogoUsableSinSugerencias()
    {
        // Arrange
        _servicio.ListarValoresDeClasificacionAsync(5, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<ValorDelProveedorDto>>(new InvalidOperationException("sin base")));
        var vm = new NuevoItemCatalogoViewModel(_servicio, NullLogger<NuevoItemCatalogoViewModel>.Instance);

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert
        vm.RubrosSugeridos.Should().BeEmpty();
        vm.CategoriasSugeridas.Should().BeEmpty();
        vm.MarcasSugeridas.Should().BeEmpty();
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
                && d.RubroProveedor == "Papelería"
                && d.CategoriaProveedor == null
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
