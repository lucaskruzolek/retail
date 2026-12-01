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
    private readonly IRubroService _rubros = Substitute.For<IRubroService>();
    private readonly ICategoriaService _categorias = Substitute.For<ICategoriaService>();
    private readonly IMarcaService _marcas = Substitute.For<IMarcaService>();

    public NuevoItemCatalogoViewModelTests()
    {
        // Por defecto el comercio no tiene taxonomía: cada test agrega la que necesita.
        _rubros.ListarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new List<RubroDto>());
        _categorias.ListarAsync(Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(new List<CategoriaDto>());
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
        return new NuevoItemCatalogoViewModel(_servicio, _rubros, _categorias, _marcas, NullLogger<NuevoItemCatalogoViewModel>.Instance);
    }

    private void ConTaxonomiaDelComercio()
    {
        _rubros.ListarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new List<RubroDto>
        {
            new() { IdRubro = 1, NombreRubro = "Escolar" },
            new() { IdRubro = 2, NombreRubro = "Papelería" }
        });
        _categorias.ListarAsync(Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>()).Returns(new List<CategoriaDto>
        {
            new() { IdCategoria = 10, NombreCategoria = "Mochilas", IdRubro = 1, NombreRubro = "Escolar" },
            new() { IdCategoria = 11, NombreCategoria = "Cuadernos", IdRubro = 2, NombreRubro = "Papelería" }
        });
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
    public async Task InicializarAsync_ProveedorSinTextosDeClasificacion_SugiereLaTaxonomiaDelComercio()
    {
        // Arrange: como las planillas reales, que no mapean rubro, categoría ni marca.
        ConTaxonomiaDelComercio();
        var vm = CrearViewModel();

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert
        vm.RubrosSugeridos.Should().Equal("Escolar", "Papelería");
        vm.CategoriasSugeridas.Should().Equal("Cuadernos", "Mochilas");
        vm.MarcasSugeridas.Should().Equal("Faber-Castell", "Rivadavia");
    }

    [Fact]
    public async Task InicializarAsync_ConAmbasFuentes_CombinaSinRepetirIgnorandoMayusculas()
    {
        // Arrange
        ConTaxonomiaDelComercio();
        var vm = CrearViewModel(
            Categoria("PAPELERÍA", "Cuadernos"),
            Categoria("Librería", "Agendas"),
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = "rivadavia", CantidadDeItems = 4 },
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = "Ledesma", CantidadDeItems = 2 });

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert: el nombre del comercio va primero y gana sobre la variante del proveedor.
        vm.RubrosSugeridos.Should().Equal("Escolar", "Librería", "Papelería");
        vm.CategoriasSugeridas.Should().Equal("Agendas", "Cuadernos", "Mochilas");
        vm.MarcasSugeridas.Should().Equal("Faber-Castell", "Ledesma", "Rivadavia");
    }

    [Fact]
    public async Task Rubro_DelComercio_FiltraLasCategoriasDeEseRubro()
    {
        // Arrange
        ConTaxonomiaDelComercio();
        var vm = CrearViewModel();
        await vm.InicializarAsync(Proveedor);

        // Act
        vm.Rubro = "escolar";

        // Assert
        vm.CategoriasSugeridas.Should().Equal("Mochilas");
    }

    [Fact]
    public async Task InicializarAsync_CuandoFallaUnaFuente_SugiereLasDemas()
    {
        // Arrange
        ConTaxonomiaDelComercio();
        _servicio.ListarValoresDeClasificacionAsync(5, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<ValorDelProveedorDto>>(new InvalidOperationException("sin base")));
        _marcas.ListarAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<MarcaDto>>(new InvalidOperationException("sin base")));
        var vm = Construir();

        // Act
        await vm.InicializarAsync(Proveedor);

        // Assert: el diálogo sigue usable con lo que sí se pudo cargar.
        vm.RubrosSugeridos.Should().Equal("Escolar", "Papelería");
        vm.CategoriasSugeridas.Should().Equal("Cuadernos", "Mochilas");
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
