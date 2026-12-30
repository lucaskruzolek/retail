using System.Linq.Expressions;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Articulos;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.Validators.Articulos;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class InventarioServiceTests
{
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IRepository<Categoria> _categoriaRepository;
    private readonly IRepository<Marca> _marcaRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICatalogoProveedorQueryService _catalogoQueryService;
    private readonly IConfiguracionComercialService _configuracionComercial;
    private readonly CrearArticuloValidator _crearValidator;
    private readonly ActualizarArticuloValidator _actualizarValidator;
    private readonly InventarioService _sut;

    public InventarioServiceTests()
    {
        _articuloRepository = Substitute.For<IRepository<Articulo>>();
        _categoriaRepository = Substitute.For<IRepository<Categoria>>();
        _marcaRepository = Substitute.For<IRepository<Marca>>();
        _unitOfWork = Substitute.For<IUnitOfWork>();
        _catalogoQueryService = Substitute.For<ICatalogoProveedorQueryService>();
        _configuracionComercial = Substitute.For<IConfiguracionComercialService>();
        _configuracionComercial.ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>()).Returns(RedondeoPrecioEnum.EnteroMasCercano);
        _crearValidator = new CrearArticuloValidator();
        _actualizarValidator = new ActualizarArticuloValidator();

        _sut = new InventarioService(
            _articuloRepository,
            _categoriaRepository,
            _marcaRepository,
            _unitOfWork,
            _crearValidator,
            _actualizarValidator,
            new CrearPresentacionValidator(),
            new FraccionarValidator(),
            new ConsultaArticulosValidator(),
            _catalogoQueryService,
            _configuracionComercial);
    }

    [Fact]
    public async Task ListarArticulosAsync_DebeRetornarArticulosConNombresDeCategoriaYMarca()
    {
        // Arrange
        var categorias = new List<Categoria>
        {
            CategoriaConId(1, "Escolar")
        };
        var marcas = new List<Marca>
        {
            MarcaConId(2, "Rivadavia")
        };
        var cuaderno = new Articulo
        {
            Id = 10,
            Descripcion = "Cuaderno 50 Hojas",
            CostoReposicion = 1000m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 1500m,
            StockActual = 8,
            StockMinimo = 5,
            EsServicio = false
        };
        cuaderno.Clasificar(1, OrigenClasificacionEnum.Manual, 2, OrigenClasificacionEnum.Manual);
        var articulos = new List<Articulo> { cuaderno };

        _articuloRepository.ListAllAsync(includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(articulos);
        _categoriaRepository.ListAllAsync(includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(categorias);
        _marcaRepository.ListAllAsync(includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(marcas);

        // Act
        var resultado = await _sut.ListarArticulosAsync();

        // Assert
        resultado.Should().HaveCount(1);
        resultado[0].Descripcion.Should().Be("Cuaderno 50 Hojas");
        resultado[0].CategoriaNombre.Should().Be("Escolar");
        resultado[0].MarcaNombre.Should().Be("Rivadavia");
        resultado[0].PrecioVenta.Should().Be(1500m);
        resultado[0].StockBajo.Should().BeFalse();
    }

    [Fact]
    public async Task CrearArticuloAsync_ConDatosValidos_DebeCrearYPersistir()
    {
        // Arrange
        var dto = new CrearArticuloDto
        {
            CodigoBarras = "7791234567890",
            Descripcion = "Bolígrafo Azul",
            IdCategoria = 1,
            IdMarca = 1,
            CostoReposicion = 200m,
            PorcentajeGanancia = 50m,
            StockActual = 50,
            StockMinimo = 10,
            EsServicio = false
        };

        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);

        _categoriaRepository.GetByIdAsync(1, Arg.Any<CancellationToken>())
            .Returns(CategoriaConId(1, "Librería"));
        _marcaRepository.GetByIdAsync(1, Arg.Any<CancellationToken>())
            .Returns(MarcaConId(1, "Bic"));

        // Act
        var resultado = await _sut.CrearArticuloAsync(dto);

        // Assert
        resultado.Should().NotBeNull();
        resultado.Descripcion.Should().Be("Bolígrafo Azul");
        resultado.PrecioVenta.Should().Be(300m);
        resultado.CategoriaNombre.Should().Be("Librería");
        resultado.MarcaNombre.Should().Be("Bic");

        await _articuloRepository.Received(1).AddAsync(Arg.Is<Articulo>(a =>
            a.Descripcion == "Bolígrafo Azul" &&
            a.PrecioVenta == 300m), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearArticuloAsync_ConCodigoBarrasDuplicado_DebeLanzarDomainException()
    {
        // Arrange
        var dto = new CrearArticuloDto
        {
            CodigoBarras = "7791234567890",
            Descripcion = "Duplicado",
            IdCategoria = 1,
            IdMarca = 1,
            CostoReposicion = 100m,
            PorcentajeGanancia = 20m,
            StockActual = 10,
            StockMinimo = 2,
            EsServicio = false
        };

        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([new Articulo { Id = 5, CodigoBarras = "7791234567890", Descripcion = "Existente" }]);

        // Act
        var act = () => _sut.CrearArticuloAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("*Ya existe un artículo activo con el código de barras*");
        await _articuloRepository.DidNotReceive().AddAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearArticuloAsync_ConCodigoBarrasNulo_DebeCrearExitosamente()
    {
        // Arrange
        var dto = new CrearArticuloDto
        {
            CodigoBarras = null,
            Descripcion = "Vasija de Cerámica Hecha a Mano",
            IdCategoria = 1,
            IdMarca = 1,
            CostoReposicion = 800m,
            PorcentajeGanancia = 50m,
            StockActual = 3,
            StockMinimo = 1,
            EsServicio = false
        };

        // Act
        var resultado = await _sut.CrearArticuloAsync(dto);

        // Assert
        resultado.Should().NotBeNull();
        resultado.CodigoBarras.Should().BeNull();
        resultado.PrecioVenta.Should().Be(1200m);

        await _articuloRepository.Received(1).AddAsync(Arg.Is<Articulo>(a => a.CodigoBarras == null), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearArticuloAsync_ConCategoriaYMarcaNulas_DebeCrearConValoresNulosYTextosPorDefecto()
    {
        // Arrange
        var dto = new CrearArticuloDto
        {
            CodigoBarras = null,
            Descripcion = "Servicio de Plastificado",
            IdCategoria = null,
            IdMarca = null,
            CostoReposicion = 0m,
            PorcentajeGanancia = 0m,
            StockActual = 0,
            StockMinimo = 0,
            EsServicio = true,
            PrecioVenta = 250m
        };

        // Act
        var resultado = await _sut.CrearArticuloAsync(dto);

        // Assert
        resultado.Should().NotBeNull();
        resultado.IdCategoria.Should().BeNull();
        resultado.CategoriaNombre.Should().Be("Sin categoría");
        resultado.IdMarca.Should().BeNull();
        resultado.MarcaNombre.Should().Be("Sin marca");

        await _articuloRepository.Received(1).AddAsync(
            Arg.Is<Articulo>(a => a.IdCategoria == null && a.IdMarca == null),
            Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearArticuloAsync_ServicioConPrecioManual_GuardaElPrecioConCostoYMarkupEnCero()
    {
        // Arrange: una fotocopia no tiene un costo calculable, el precio se carga directo
        var dto = new CrearArticuloDto
        {
            Descripcion = "Fotocopia simple",
            CostoReposicion = 0m,
            PorcentajeGanancia = 0m,
            StockActual = 0,
            StockMinimo = 0,
            EsServicio = true,
            PrecioVenta = 120m
        };

        // Act
        var resultado = await _sut.CrearArticuloAsync(dto);

        // Assert
        resultado.PrecioVenta.Should().Be(120m);
        resultado.CostoReposicion.Should().Be(0m);
        await _articuloRepository.Received(1).AddAsync(
            Arg.Is<Articulo>(a => a.EsServicio && a.PrecioVenta == 120m && a.CostoReposicion == 0m && a.PorcentajeGanancia == 0m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_ConDatosValidos_DebeActualizarYPersistir()
    {
        // Arrange
        var articuloExistente = new Articulo
        {
            Id = 1,
            Descripcion = "Antiguo",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m,
            StockActual = 10,
            StockMinimo = 2,
            EsServicio = false
        };
        articuloExistente.Clasificar(1, OrigenClasificacionEnum.Manual, 1, OrigenClasificacionEnum.Manual);

        var dto = new ActualizarArticuloDto
        {
            IdArticulo = 1,
            CodigoBarras = "7799999999999",
            Descripcion = "Actualizado",
            IdCategoria = 2,
            IdMarca = 3,
            CostoReposicion = 200m,
            PorcentajeGanancia = 30m,
            StockActual = 15,
            StockMinimo = 4,
            AvisaStockBajo = true,
            EsServicio = false
        };

        _articuloRepository.GetByIdWithIncludesAsync(1, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Articulo, object>>[]>())
            .Returns(articuloExistente);
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);

        // Act
        var resultado = await _sut.ActualizarArticuloAsync(dto);

        // Assert
        resultado.Descripcion.Should().Be("Actualizado");
        resultado.PrecioVenta.Should().Be(260m);
        articuloExistente.Descripcion.Should().Be("Actualizado");
        articuloExistente.PrecioVenta.Should().Be(260m);

        await _articuloRepository.Received(1).UpdateAsync(articuloExistente, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_ProductoConPrecioManual_LoGuardaSinLaPoliticaDeRedondeo()
    {
        // Arrange: la política lleva a múltiplos de 100, pero este artículo se vende a $20
        var articulo = ArticuloDeDoceConRedondeoACien();

        // Act
        var resultado = await _sut.ActualizarArticuloAsync(DtoDeArticuloDeDoce(precioVenta: 20m));

        // Assert
        resultado.PrecioVenta.Should().Be(20m);
        articulo.PrecioVenta.Should().Be(20m);
        articulo.CostoReposicion.Should().Be(12m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_PrecioManualMenorQueElCosto_RechazaYDescartaLosCambios()
    {
        // Arrange
        ArticuloDeDoceConRedondeoACien();

        // Act
        var act = () => _sut.ActualizarArticuloAsync(DtoDeArticuloDeDoce(precioVenta: 10m));

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*menor que el costo*");
        _unitOfWork.Received(1).DescartarCambios();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private Articulo ArticuloDeDoceConRedondeoACien()
    {
        var articulo = new Articulo
        {
            Id = 1,
            Descripcion = "Caramelo",
            CostoReposicion = 12m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 100m
        };
        _configuracionComercial.ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>())
            .Returns(RedondeoPrecioEnum.MultiploDe100Superior);
        _articuloRepository.GetByIdWithIncludesAsync(1, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Articulo, object>>[]>())
            .Returns(articulo);
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        return articulo;
    }

    private static ActualizarArticuloDto DtoDeArticuloDeDoce(decimal? precioVenta) => new()
    {
        IdArticulo = 1,
        Descripcion = "Caramelo",
        CostoReposicion = 12m,
        PorcentajeGanancia = 40m,
        StockActual = 0,
        StockMinimo = 0,
        AvisaStockBajo = true,
        EsServicio = false,
        PrecioVenta = precioVenta
    };

    [Fact]
    public async Task BajaArticuloAsync_ArticuloExistente_DebeMarcarComoEliminadoYPersistir()
    {
        // Arrange
        var articulo = new Articulo
        {
            Id = 1,
            Descripcion = "Articulo para baja"
        };

        _articuloRepository.GetByIdWithIncludesAsync(1, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Articulo, object>>[]>())
            .Returns(articulo);

        // Act
        await _sut.BajaArticuloAsync(1);

        // Assert
        articulo.IsDeleted.Should().BeTrue();
        await _articuloRepository.Received(1).UpdateAsync(articulo, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ObtenerAlertasStockMinimoAsync_DebeFiltrarSoloArticulosCriticos()
    {
        // Arrange
        var articulosCriticos = new List<Articulo>
        {
            new() { Id = 1, Descripcion = "Lápiz Negro", StockActual = 2, StockMinimo = 5, EsServicio = false }
        };

        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(articulosCriticos);

        // Act
        var resultado = await _sut.ObtenerAlertasStockMinimoAsync();

        // Assert
        resultado.Should().HaveCount(1);
        resultado[0].Descripcion.Should().Be("Lápiz Negro");
        resultado[0].Deficit.Should().Be(3);
    }

    [Fact]
    public async Task ActualizarCostoYPrecioAsync_DebeRecalcularPrecioYPersistir()
    {
        // Arrange
        var articulo = new Articulo
        {
            Id = 1,
            Descripcion = "Resma A4",
            CostoReposicion = 4000m,
            PorcentajeGanancia = 25m,
            PrecioVenta = 5000m
        };

        _articuloRepository.GetByIdAsync(1, includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(articulo);

        // Act
        await _sut.ActualizarCostoYPrecioAsync(1, 5000m);

        // Assert
        articulo.CostoReposicion.Should().Be(5000m);
        articulo.PrecioVenta.Should().Be(6250m);
        await _articuloRepository.Received(1).UpdateAsync(articulo, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListarCategoriasAsync_DebeRetornarCategoriasOrdenadas()
    {
        // Arrange
        var categorias = new List<Categoria>
        {
            CategoriaConId(2, "Oficina"),
            CategoriaConId(1, "Artística")
        };

        _categoriaRepository.ListAllAsync(includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(categorias);

        // Act
        var resultado = await _sut.ListarCategoriasAsync();

        // Assert
        resultado.Should().HaveCount(2);
        resultado[0].NombreCategoria.Should().Be("Artística");
        resultado[1].NombreCategoria.Should().Be("Oficina");
    }

    [Fact]
    public async Task ListarCategoriasAsync_CategoriaDeUnRubro_InformaSuRubro()
    {
        // Arrange: el filtro por rubro de Artículos acota las categorías con este dato (RF-04).
        var categoria = Categoria.Crear("Cuadernos", 7);
        categoria.Id = 3;
        _categoriaRepository.ListAllAsync(includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(new List<Categoria> { categoria });

        // Act
        var resultado = await _sut.ListarCategoriasAsync();

        // Assert
        resultado.Single().IdRubro.Should().Be(7);
    }

    [Fact]
    public async Task ListarMarcasAsync_DebeRetornarMarcasOrdenadas()
    {
        // Arrange
        var marcas = new List<Marca>
        {
            MarcaConId(2, "Pelikan"),
            MarcaConId(1, "Faber-Castell")
        };

        _marcaRepository.ListAllAsync(includeDeleted: false, Arg.Any<CancellationToken>())
            .Returns(marcas);

        // Act
        var resultado = await _sut.ListarMarcasAsync();

        // Assert
        resultado.Should().HaveCount(2);
        resultado[0].NombreMarca.Should().Be("Faber-Castell");
        resultado[1].NombreMarca.Should().Be("Pelikan");
    }

    // ---------- Tratamiento de IVA (FE-06, FE-08) ----------

    [Fact]
    public async Task CrearArticuloAsync_ConTratamientoExento_CreaElArticuloExentoYLoInformaEnElDto()
    {
        // Arrange
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        Articulo? agregado = null;
        await _articuloRepository.AddAsync(Arg.Do<Articulo>(a => agregado = a), Arg.Any<CancellationToken>());

        var dto = new CrearArticuloDto
        {
            Descripcion = "Libro de cuentos",
            CostoReposicion = 4000m,
            PorcentajeGanancia = 50m,
            StockActual = 3,
            StockMinimo = 1,
            EsServicio = false,
            TratamientoIva = TratamientoIvaEnum.Exento
        };

        // Act
        var resultado = await _sut.CrearArticuloAsync(dto);

        // Assert
        agregado.Should().NotBeNull();
        agregado!.TratamientoIva.Should().Be(TratamientoIvaEnum.Exento);
        resultado.TratamientoIva.Should().Be(TratamientoIvaEnum.Exento);
    }

    [Fact]
    public async Task CrearArticuloAsync_SinIndicarTratamiento_QuedaGravadoAl21()
    {
        // Arrange
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        Articulo? agregado = null;
        await _articuloRepository.AddAsync(Arg.Do<Articulo>(a => agregado = a), Arg.Any<CancellationToken>());

        var dto = new CrearArticuloDto
        {
            Descripcion = "Cuaderno",
            CostoReposicion = 1000m,
            PorcentajeGanancia = 50m,
            StockActual = 3,
            StockMinimo = 1,
            EsServicio = false
        };

        // Act
        await _sut.CrearArticuloAsync(dto);

        // Assert
        agregado!.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado21);
    }

    [Fact]
    public async Task CambiarTratamientoIvaAsync_OrigenConPresentaciones_PropagaALasDerivadasYGuardaUnaVez()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        // Act
        await _sut.CambiarTratamientoIvaAsync(origen.Id, TratamientoIvaEnum.Gravado10_5);

        // Assert
        origen.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado10_5);
        derivado.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado10_5);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarTratamientoIvaAsync_PresentacionDerivada_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        // Act
        var act = async () => await _sut.CambiarTratamientoIvaAsync(derivado.Id, TratamientoIvaEnum.Exento);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*origen*");
        derivado.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado21);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task CambiarTratamientoIvaAsync_ArticuloInexistente_LanzaDomainException()
    {
        // Arrange
        PrepararTienda();

        // Act
        var act = async () => await _sut.CambiarTratamientoIvaAsync(99, TratamientoIvaEnum.Exento);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*99*");
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    // ---------- Presentaciones derivadas y fraccionamiento (RF-21) ----------

    [Fact]
    public async Task CrearPresentacionAsync_OrigenValido_CreaDerivadoConCostoDerivadoYDatosHeredados()
    {
        // Arrange
        var origen = CrearOrigen();
        PrepararTienda(origen);
        Articulo? agregado = null;
        await _articuloRepository.AddAsync(Arg.Do<Articulo>(a => agregado = a), Arg.Any<CancellationToken>());

        var dto = new CrearPresentacionDto
        {
            IdArticuloOrigen = 1,
            UnidadesPorOrigen = 100,
            Descripcion = "Sobre manila (unidad)",
            CodigoBarras = "512",
            PorcentajeGanancia = 100m,
            StockMinimo = 20
        };

        // Act
        var resultado = await _sut.CrearPresentacionAsync(dto);

        // Assert
        agregado.Should().NotBeNull();
        agregado!.IdArticuloOrigen.Should().Be(1);
        agregado.UnidadesPorOrigen.Should().Be(100);
        agregado.CostoReposicion.Should().Be(10m);
        agregado.PrecioVenta.Should().Be(20m);
        agregado.StockActual.Should().Be(0);
        agregado.StockMinimo.Should().Be(20);
        agregado.IdCategoria.Should().Be(3);
        agregado.IdMarca.Should().Be(4);
        resultado.EsDerivado.Should().BeTrue();
        resultado.UnidadesPorOrigen.Should().Be(100);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearPresentacionAsync_OrigenInexistente_LanzaDomainException()
    {
        // Arrange
        PrepararTienda();

        // Act
        var act = () => _sut.CrearPresentacionAsync(PresentacionDe(idOrigen: 99));

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*99*");
        await _articuloRepository.DidNotReceive().AddAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearPresentacionAsync_OrigenEsDerivado_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        // Act
        var act = () => _sut.CrearPresentacionAsync(PresentacionDe(idOrigen: derivado.Id));

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*un solo nivel*");
        await _articuloRepository.DidNotReceive().AddAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearPresentacionAsync_CodigoBarrasDuplicado_LanzaDomainException()
    {
        // Arrange
        var otro = new Articulo { Id = 7, Descripcion = "Otro", CodigoBarras = "7790001" };
        PrepararTienda(CrearOrigen(), otro);

        // Act
        var act = () => _sut.CrearPresentacionAsync(PresentacionDe(idOrigen: 1) with { CodigoBarras = "7790001" });

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*7790001*");
        await _articuloRepository.DidNotReceive().AddAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FraccionarAsync_StockSuficiente_ActualizaAmbosStocksConUnSoloSaveChanges()
    {
        // Arrange
        var origen = CrearOrigen(stock: 5);
        var derivado = CrearDerivado(origen, stock: 3);
        PrepararTienda(origen, derivado);

        // Act
        var unidades = await _sut.FraccionarAsync(new FraccionarDto { IdArticuloDerivado = 2, CantidadOrigen = 2 });

        // Assert
        unidades.Should().Be(200);
        origen.StockActual.Should().Be(3);
        derivado.StockActual.Should().Be(203);
        await _articuloRepository.Received(1).UpdateAsync(origen, Arg.Any<CancellationToken>());
        await _articuloRepository.Received(1).UpdateAsync(derivado, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FraccionarAsync_StockInsuficiente_NoGuarda()
    {
        // Arrange
        var origen = CrearOrigen(stock: 1);
        var derivado = CrearDerivado(origen, stock: 3);
        PrepararTienda(origen, derivado);

        // Act
        var act = () => _sut.FraccionarAsync(new FraccionarDto { IdArticuloDerivado = 2, CantidadOrigen = 2 });

        // Assert
        await act.Should().ThrowAsync<StockInsuficienteException>();
        origen.StockActual.Should().Be(1);
        derivado.StockActual.Should().Be(3);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FraccionarAsync_FallaElGuardado_PropagaLaExcepcion()
    {
        // Arrange
        var origen = CrearOrigen(stock: 5);
        var derivado = CrearDerivado(origen, stock: 3);
        PrepararTienda(origen, derivado);
        _unitOfWork
            .SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConflictoDeConcurrenciaException());

        // Act
        var act = () => _sut.FraccionarAsync(new FraccionarDto { IdArticuloDerivado = 2, CantidadOrigen = 2 });

        // Assert: el descarte de los cambios lo garantiza la Unit of Work (UnitOfWorkIntegrationTests)
        await act.Should().ThrowAsync<ConflictoDeConcurrenciaException>();
    }

    [Fact]
    public async Task FraccionarAsync_ArticuloNoDerivado_LanzaDomainException()
    {
        // Arrange
        PrepararTienda(CrearOrigen());

        // Act
        var act = () => _sut.FraccionarAsync(new FraccionarDto { IdArticuloDerivado = 1, CantidadOrigen = 1 });

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*no es una presentación derivada*");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FraccionarAsync_OrigenDadoDeBaja_LanzaDomainException()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        origen.MarkAsDeleted();
        PrepararTienda(origen, derivado);

        // Act
        var act = () => _sut.FraccionarAsync(new FraccionarDto { IdArticuloDerivado = 2, CantidadOrigen = 1 });

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*dado de baja*");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FraccionarAsync_CantidadMenorAUno_LanzaValidationException()
    {
        // Act
        var act = () => _sut.FraccionarAsync(new FraccionarDto { IdArticuloDerivado = 2, CantidadOrigen = 0 });

        // Assert
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
    }

    [Fact]
    public async Task BajaArticuloAsync_OrigenConPresentacionesActivas_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        var origen = CrearOrigen();
        PrepararTienda(origen, CrearDerivado(origen));

        // Act
        var act = () => _sut.BajaArticuloAsync(1);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*Sobre manila (unidad)*");
        origen.IsDeleted.Should().BeFalse();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BajaArticulosAsync_OrigenJuntoConSuPresentacion_DaDeBajaAmbosEnUnSoloGuardado()
    {
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        await _sut.BajaArticulosAsync([1, 2]);

        origen.IsDeleted.Should().BeTrue();
        derivado.IsDeleted.Should().BeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BajaArticulosAsync_UnoBloqueado_NoDaDeBajaNinguno()
    {
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        var otro = new Articulo { Id = 3, Descripcion = "Goma" };
        PrepararTienda(origen, derivado, otro);

        var act = () => _sut.BajaArticulosAsync([3, 1]);

        await act.Should().ThrowAsync<DomainException>();
        otro.IsDeleted.Should().BeFalse();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarCategoriaAsync_CategoriaExistente_AsignaConOrigenManualYConservaLaMarca()
    {
        var articulo = new Articulo { Id = 1, Descripcion = "Goma" };
        articulo.Clasificar(1, OrigenClasificacionEnum.Manual, 2, OrigenClasificacionEnum.Manual);
        PrepararTienda(articulo);
        _categoriaRepository.GetByIdAsync(5, false, Arg.Any<CancellationToken>()).Returns(CategoriaConId(5, "Arte"));

        await _sut.CambiarCategoriaAsync([1], 5);

        articulo.IdCategoria.Should().Be(5);
        articulo.OrigenCategoria.Should().Be(OrigenClasificacionEnum.Manual);
        articulo.IdMarca.Should().Be(2);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarCategoriaAsync_CategoriaInexistente_LanzaDomainExceptionSinGuardar()
    {
        var act = () => _sut.CambiarCategoriaAsync([1], 99);

        await act.Should().ThrowAsync<DomainException>();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BajaArticuloAsync_PresentacionDerivada_LaDaDeBaja()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        // Act
        await _sut.BajaArticuloAsync(2);

        // Assert
        derivado.IsDeleted.Should().BeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_CambiaCostoDelOrigen_PropagaASusPresentaciones()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        // Act
        await _sut.ActualizarArticuloAsync(EdicionDe(origen, costo: 2000m, esServicio: false));

        // Assert
        derivado.CostoReposicion.Should().Be(20m);
        derivado.PrecioVenta.Should().Be(30m);
        await _articuloRepository.Received(1).UpdateAsync(derivado, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_OrigenConPresentacionesPasaAServicio_LanzaDomainException()
    {
        // Arrange
        var origen = CrearOrigen();
        PrepararTienda(origen, CrearDerivado(origen));

        // Act
        var act = () => _sut.ActualizarArticuloAsync(EdicionDe(origen, costo: 1000m, esServicio: true));

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*servicio*");
        origen.EsServicio.Should().BeFalse();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- El formulario envía el estado deseado de las fuentes (Track 4.3, A-19) ----------

    [Fact]
    public async Task CrearArticuloAsync_ConFuentes_LasVinculaYMarcaLaPrincipal()
    {
        // Arrange
        var principal = CrearFuente(25, costo: 800m);
        var adicional = CrearFuente(26, costo: 750m);
        _catalogoQueryService.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns([principal, adicional]);
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var dto = new CrearArticuloDto
        {
            Descripcion = "Marcador Edding 700",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            StockActual = 0,
            StockMinimo = 1,
            EsServicio = false,
            IdsFuentes = [25, 26],
            IdCatalogoProveedor = 25
        };

        // Act
        await _sut.CrearArticuloAsync(dto);

        // Assert: el artículo todavía no tiene id; los ítems lo reconocen por la instancia
        await _articuloRepository.Received(1).AddAsync(
            Arg.Is<Articulo>(a => a.IdCatalogoProveedor == 25
                && a.CostoReposicion == 800m
                && principal.EsFuenteDe(a)
                && adicional.EsFuenteDe(a)),
            Arg.Any<CancellationToken>());
        await _catalogoQueryService.DidNotReceive().ObtenerFuentesDeArticuloAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearArticuloAsync_FuenteDeOtroArticulo_LanzaDomainExceptionYDescartaLosCambios()
    {
        // Arrange
        var ajena = CrearFuente(26, costo: 750m);
        ajena.AsignarArticulo(new Articulo { Id = 99, Descripcion = "Otro" });
        _catalogoQueryService.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns([ajena]);
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var dto = new CrearArticuloDto
        {
            Descripcion = "Marcador Edding 700",
            CostoReposicion = 800m,
            PorcentajeGanancia = 50m,
            StockActual = 0,
            StockMinimo = 1,
            EsServicio = false,
            IdsFuentes = [26]
        };

        // Act
        var act = () => _sut.CrearArticuloAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*ya es fuente de otro artículo*");
        _unitOfWork.Received(1).DescartarCambios();
        await _articuloRepository.DidNotReceive().AddAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_CambiaLaPrincipalAUnaNueva_LaAnteriorSigueComoFuenteYTomaElCostoDeLaNueva()
    {
        // Arrange
        var (articulo, anterior) = PrepararArticuloConPrincipal();
        var nueva = CrearFuente(26, costo: 750m);
        _catalogoQueryService.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns([nueva]);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false, idCatalogoProveedor: 26, idsFuentes: [25, 26]);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        articulo.IdCatalogoProveedor.Should().Be(26);
        articulo.CostoReposicion.Should().Be(750m);
        nueva.EsFuenteDe(articulo).Should().BeTrue();
        anterior.EsFuenteDe(articulo).Should().BeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_PromueveUnaAdicional_TomaSuCostoSinBuscarItemsNuevos()
    {
        // Arrange
        var adicional = CrearFuente(26, costo: 750m);
        var (articulo, anterior) = PrepararArticuloConPrincipal(adicional);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false, idCatalogoProveedor: 26, idsFuentes: [25, 26]);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        articulo.IdCatalogoProveedor.Should().Be(26);
        articulo.CostoReposicion.Should().Be(750m);
        anterior.EsFuenteDe(articulo).Should().BeTrue();
        await _catalogoQueryService.DidNotReceive().ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_MismaPrincipalConCostoEditado_ReemplazaElCostoPorElDeLaPrincipal()
    {
        // Arrange (con principal el costo no se edita a mano: lo fija siempre la principal)
        var (articulo, _) = PrepararArticuloConPrincipal();
        var edicion = EdicionDe(articulo, costo: 820m, esServicio: false, idCatalogoProveedor: 25);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        articulo.CostoReposicion.Should().Be(800m);
        articulo.PrecioVenta.Should().Be(1200m);
        articulo.IdCatalogoProveedor.Should().Be(25);
    }

    [Fact]
    public async Task ActualizarArticuloAsync_SinPrincipal_ConservaElCostoDelFormulario()
    {
        // Arrange
        var (articulo, _) = PrepararArticuloConPrincipal();
        var edicion = EdicionDe(articulo, costo: 820m, esServicio: false);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        articulo.IdCatalogoProveedor.Should().BeNull();
        articulo.CostoReposicion.Should().Be(820m);
    }

    [Fact]
    public async Task ActualizarArticuloAsync_QuitaUnaAdicional_LaLiberaYConservaLaPrincipal()
    {
        // Arrange
        var adicional = CrearFuente(26, costo: 750m);
        var (articulo, principal) = PrepararArticuloConPrincipal(adicional);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false, idCatalogoProveedor: 25);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        adicional.EstaVinculado.Should().BeFalse();
        principal.EsFuenteDe(articulo).Should().BeTrue();
        articulo.IdCatalogoProveedor.Should().Be(25);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_QuitaLaPrincipal_QuedaSinPrincipalConLaAdicionalYElCostoDelFormulario()
    {
        // Arrange (M3: no se elige otra principal sola, J5)
        var adicional = CrearFuente(26, costo: 750m);
        var (articulo, principal) = PrepararArticuloConPrincipal(adicional);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false, idsFuentes: [26]);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        articulo.IdCatalogoProveedor.Should().BeNull();
        articulo.CostoReposicion.Should().Be(800m);
        principal.EstaVinculado.Should().BeFalse();
        adicional.EsFuenteDe(articulo).Should().BeTrue();
    }

    [Fact]
    public async Task ActualizarArticuloAsync_SinFuentes_LiberaTodasYQuitaLaPrincipal()
    {
        // Arrange
        var adicional = CrearFuente(26, costo: 750m);
        var (articulo, principal) = PrepararArticuloConPrincipal(adicional);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false);

        // Act
        await _sut.ActualizarArticuloAsync(edicion);

        // Assert
        articulo.IdCatalogoProveedor.Should().BeNull();
        principal.EstaVinculado.Should().BeFalse();
        adicional.EstaVinculado.Should().BeFalse();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_FuenteDeOtroArticulo_LanzaDomainExceptionYDescartaLosCambios()
    {
        // Arrange
        var (articulo, _) = PrepararArticuloConPrincipal();
        var ajena = CrearFuente(26, costo: 750m);
        ajena.AsignarArticulo(new Articulo { Id = 99, Descripcion = "Otro" });
        _catalogoQueryService.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns([ajena]);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false, idCatalogoProveedor: 26, idsFuentes: [25, 26]);

        // Act
        var act = () => _sut.ActualizarArticuloAsync(edicion);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*ya es fuente de otro artículo*");
        _unitOfWork.Received(1).DescartarCambios();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarArticuloAsync_ItemInexistente_LanzaDomainExceptionYDescartaLosCambios()
    {
        // Arrange: el ítem se dio de baja mientras el formulario estaba abierto
        var (articulo, _) = PrepararArticuloConPrincipal();
        _catalogoQueryService.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var edicion = EdicionDe(articulo, costo: 800m, esServicio: false, idCatalogoProveedor: 25, idsFuentes: [25, 26]);

        // Act
        var act = () => _sut.ActualizarArticuloAsync(edicion);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*ID 26*");
        _unitOfWork.Received(1).DescartarCambios();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ObtenerFuentesDeArticuloAsync_ConConsulta_DelegaEnIArticuloQueryService()
    {
        // Arrange
        var consulta = Substitute.For<IArticuloQueryService>();
        IReadOnlyList<FuenteArticuloDto> fuentes = [new FuenteArticuloDto { IdCatalogoProveedor = 25, EsPrincipal = true }];
        consulta.ObtenerFuentesAsync(10, Arg.Any<CancellationToken>()).Returns(fuentes);
        var sut = new InventarioService(
            _articuloRepository,
            _categoriaRepository,
            _marcaRepository,
            _unitOfWork,
            _crearValidator,
            _actualizarValidator,
            new CrearPresentacionValidator(),
            new FraccionarValidator(),
            new ConsultaArticulosValidator(),
            _catalogoQueryService,
            _configuracionComercial,
            consulta);

        // Act
        var resultado = await sut.ObtenerFuentesDeArticuloAsync(10);

        // Assert
        resultado.Should().BeSameAs(fuentes);
    }

    [Fact]
    public async Task ObtenerFuentesDeArticuloAsync_SinConsulta_LanzaInvalidOperationException()
    {
        // Act
        var act = () => _sut.ObtenerFuentesDeArticuloAsync(10);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*IArticuloQueryService*");
    }

    [Fact]
    public async Task BuscarArticulosParaVincularAsync_ConTermino_DelegaConLimiteSinTraerLaTienda()
    {
        // Arrange
        var consultaService = Substitute.For<IArticuloQueryService>();
        IReadOnlyList<ArticuloVentaDto> encontrados = [new ArticuloVentaDto { IdArticulo = 10, Descripcion = "Cuaderno", PrecioVenta = 150m, StockActual = 5, EsServicio = false }];
        consultaService
            .BuscarParaVincularAsync("cuaderno", InventarioService.LimiteBusquedaParaVincular, Arg.Any<CancellationToken>())
            .Returns(encontrados);

        // Act
        var resultado = await CrearSutConConsulta(consultaService).BuscarArticulosParaVincularAsync("cuaderno");

        // Assert
        resultado.Should().BeSameAs(encontrados);
        await _articuloRepository.DidNotReceiveWithAnyArgs().ListAllAsync(default, default);
    }

    [Fact]
    public async Task BuscarArticulosParaVincularAsync_SinConsulta_LanzaInvalidOperationException()
    {
        // Act
        var act = () => _sut.BuscarArticulosParaVincularAsync("cuaderno");

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*IArticuloQueryService*");
    }

    [Fact]
    public async Task ListarArticulosPaginadosAsync_ConsultaValida_DelegaEnIArticuloQueryService()
    {
        // Arrange
        var consultaService = Substitute.For<IArticuloQueryService>();
        var pagina = new ArticulosPaginadosDto { Items = [], PaginaActual = 1, TamanoPagina = 10 };
        var consulta = new ConsultaArticulosDto
        {
            IdsCategoria = [3, 7],
            IdsProveedor = [ConsultaArticulosDto.IdProveedorManual],
            EstadosStock = [FiltroStockArticuloEnum.StockBajo]
        };
        consultaService.ObtenerArticulosPaginadosAsync(consulta, Arg.Any<CancellationToken>()).Returns(pagina);

        // Act
        var resultado = await CrearSutConConsulta(consultaService).ListarArticulosPaginadosAsync(consulta);

        // Assert
        resultado.Should().BeSameAs(pagina);
    }

    [Fact]
    public async Task ListarArticulosPaginadosAsync_ConsultaInvalida_LanzaValidationExceptionSinConsultarLaBase()
    {
        // Arrange
        var consultaService = Substitute.For<IArticuloQueryService>();
        var consulta = new ConsultaArticulosDto { IdsCategoria = [0] };

        // Act
        var act = () => CrearSutConConsulta(consultaService).ListarArticulosPaginadosAsync(consulta);

        // Assert
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        await consultaService.DidNotReceive().ObtenerArticulosPaginadosAsync(Arg.Any<ConsultaArticulosDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListarArticulosPaginadosAsync_SinConsulta_LanzaInvalidOperationException()
    {
        // Act
        var act = () => _sut.ListarArticulosPaginadosAsync(new ConsultaArticulosDto());

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*IArticuloQueryService*");
    }

    private InventarioService CrearSutConConsulta(IArticuloQueryService consultaService)
    {
        return new InventarioService(
            _articuloRepository,
            _categoriaRepository,
            _marcaRepository,
            _unitOfWork,
            _crearValidator,
            _actualizarValidator,
            new CrearPresentacionValidator(),
            new FraccionarValidator(),
            new ConsultaArticulosValidator(),
            _catalogoQueryService,
            _configuracionComercial,
            consultaService);
    }

    [Fact]
    public async Task BajaArticuloAsync_ConFuentes_LasLiberaYQuitaLaPrincipal()
    {
        // Arrange (J3)
        var (articulo, principal) = PrepararArticuloConPrincipal();
        var adicional = CrearFuente(26, costo: 750m);
        adicional.AsignarArticulo(articulo);
        _catalogoQueryService.ObtenerFuentesDeArticuloAsync(10, Arg.Any<CancellationToken>())
            .Returns([principal, adicional]);

        // Act
        await _sut.BajaArticuloAsync(10);

        // Assert
        articulo.IsDeleted.Should().BeTrue();
        articulo.IdCatalogoProveedor.Should().BeNull();
        principal.EstaVinculado.Should().BeFalse();
        adicional.EstaVinculado.Should().BeFalse();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Artículo 10 con el ítem 25 (costo 800) como fuente y principal, más las adicionales indicadas, armado con las
    /// operaciones del dominio y registrado en la tienda simulada y en el catálogo simulado.
    /// </summary>
    private (Articulo Articulo, CatalogoProveedor Principal) PrepararArticuloConPrincipal(params CatalogoProveedor[] adicionales)
    {
        var articulo = new Articulo { Id = 10, Descripcion = "Marcador Edding 700", CostoReposicion = 500m, PorcentajeGanancia = 50m };
        var principal = CrearFuente(25, costo: 800m);
        principal.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(principal, RedondeoPrecioEnum.EnteroMasCercano);
        foreach (var adicional in adicionales)
        {
            adicional.AsignarArticulo(articulo);
        }

        PrepararTienda(articulo);
        _catalogoQueryService.ObtenerPorIdAsync(25, Arg.Any<CancellationToken>()).Returns(principal);
        _catalogoQueryService.ObtenerFuentesDeArticuloAsync(10, Arg.Any<CancellationToken>())
            .Returns([principal, .. adicionales]);
        return (articulo, principal);
    }

    private static CatalogoProveedor CrearFuente(int id, decimal costo)
    {
        return new CatalogoProveedor
        {
            Id = id,
            IdProveedor = id,
            CodigoProveedor = $"COD-{id}",
            DescripcionProveedor = "Edding 700",
            CostoReposicion = costo
        };
    }

    [Fact]
    public async Task ActualizarCostoYPrecioAsync_ConPoliticaVigenteMultiploDe10Superior_RedondeaElPrecioAEsaPolitica()
    {
        // Arrange: el servicio debe pasarle al Dominio la política actual, no una fija (D-38)
        _configuracionComercial.ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>()).Returns(RedondeoPrecioEnum.MultiploDe10Superior);
        var origen = CrearOrigen();
        PrepararTienda(origen);

        // Act
        await _sut.ActualizarCostoYPrecioAsync(1, 1234m);

        // Assert: 1234 × 1,40 = 1727,60, que sube a 1730
        origen.PrecioVenta.Should().Be(1730m);
    }

    [Fact]
    public async Task ActualizarCostoYPrecioAsync_OrigenConPresentaciones_PropagaElCosto()
    {
        // Arrange
        var origen = CrearOrigen();
        var derivado = CrearDerivado(origen);
        PrepararTienda(origen, derivado);

        // Act
        await _sut.ActualizarCostoYPrecioAsync(1, 4500m);

        // Assert
        derivado.CostoReposicion.Should().Be(45m);
        derivado.PrecioVenta.Should().Be(68m); // 45 × 1,5 = 67,50 → 68 (D-38)
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CrearPresentacionAsync_SegunSilenciarOrigen_CambiaSoloElAvisoDelOrigen(bool silenciar)
    {
        // Arrange
        var origen = CrearOrigen();
        PrepararTienda(origen);

        // Act
        var presentacion = await _sut.CrearPresentacionAsync(PresentacionDe(idOrigen: 1) with { SilenciarAvisoStockOrigen = silenciar });

        // Assert
        origen.AvisaStockBajo.Should().Be(!silenciar);
        presentacion.AvisaStockBajo.Should().BeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarAvisoStockBajoAsync_VariosArticulos_CambiaLosIndicadosYSalenDeLasAlertas()
    {
        // Arrange
        var pack = new Articulo { Id = 1, Descripcion = "Pack", StockActual = 0, StockMinimo = 1 };
        var discontinuado = new Articulo { Id = 2, Descripcion = "Discontinuado", StockActual = 0, StockMinimo = 5 };
        var vigente = new Articulo { Id = 3, Descripcion = "Vigente", StockActual = 0, StockMinimo = 5 };
        PrepararTienda(pack, discontinuado, vigente);

        // Act
        await _sut.CambiarAvisoStockBajoAsync([1, 2], avisar: false);
        var alertas = await _sut.ObtenerAlertasStockMinimoAsync();

        // Assert
        alertas.Select(a => a.Descripcion).Should().Equal("Vigente");
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CambiarEstadoActivoAsync_InactivarYReactivar_SaleYVuelveALasAlertasConSuStock()
    {
        // Arrange
        var articulo = new Articulo { Id = 1, Descripcion = "Discontinuado", StockActual = 2, StockMinimo = 5 };
        PrepararTienda(articulo);

        // Act
        await _sut.CambiarEstadoActivoAsync([1], activo: false);
        var alertasInactivo = await _sut.ObtenerAlertasStockMinimoAsync();
        await _sut.CambiarEstadoActivoAsync([1], activo: true);
        var alertasReactivado = await _sut.ObtenerAlertasStockMinimoAsync();

        // Assert
        alertasInactivo.Should().BeEmpty();
        alertasReactivado.Should().ContainSingle().Which.StockActual.Should().Be(2);
    }

    [Fact]
    public async Task ActualizarArticuloAsync_SinAviso_GuardaElAvisoDesactivado()
    {
        // Arrange
        var articulo = CrearOrigen();
        PrepararTienda(articulo);

        // Act
        var resultado = await _sut.ActualizarArticuloAsync(new ActualizarArticuloDto
        {
            IdArticulo = 1,
            Descripcion = articulo.Descripcion,
            CostoReposicion = articulo.CostoReposicion,
            PorcentajeGanancia = articulo.PorcentajeGanancia,
            StockActual = 0,
            StockMinimo = 1,
            AvisaStockBajo = false,
            EsServicio = false
        });

        // Assert
        articulo.AvisaStockBajo.Should().BeFalse();
        resultado.StockBajo.Should().BeFalse();
    }

    /// <summary>
    /// Simula la tabla de artículos en memoria: <c>GetByIdAsync</c> ignora los dados de baja y <c>FindAsync</c>
    /// evalúa el predicado recibido, así el test verifica la condición del filtro (no su traducción a SQL).
    /// </summary>
    private void PrepararTienda(params Articulo[] articulos)
    {
        _articuloRepository.GetByIdAsync(Arg.Any<int>(), false, Arg.Any<CancellationToken>())
            .Returns(llamada => articulos.FirstOrDefault(a => a.Id == llamada.ArgAt<int>(0) && !a.IsDeleted));

        _articuloRepository.GetByIdWithIncludesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Articulo, object>>[]>())
            .Returns(llamada => articulos.FirstOrDefault(a => a.Id == llamada.ArgAt<int>(0) && !a.IsDeleted));

        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(llamada => articulos
                .Where(a => !a.IsDeleted)
                .Where(llamada.Arg<Expression<Func<Articulo, bool>>>().Compile())
                .ToList());
    }

    private static Articulo CrearOrigen(int stock = 5)
    {
        var origen = new Articulo
        {
            Id = 1,
            Descripcion = "Sobre manila (pack x100)",
            CostoReposicion = 1000m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 1400m,
            StockActual = stock,
            StockMinimo = 1
        };
        origen.Clasificar(3, OrigenClasificacionEnum.Manual, 4, OrigenClasificacionEnum.Manual);
        return origen;
    }

    private static Articulo CrearDerivado(Articulo origen, int stock = 0)
    {
        var derivado = new Articulo
        {
            Id = 2,
            Descripcion = "Sobre manila (unidad)",
            PorcentajeGanancia = 50m,
            StockActual = stock
        };
        derivado.DefinirComoPresentacionDe(origen, 100, RedondeoPrecioEnum.EnteroMasCercano);
        return derivado;
    }

    private static CrearPresentacionDto PresentacionDe(int idOrigen)
    {
        return new CrearPresentacionDto
        {
            IdArticuloOrigen = idOrigen,
            UnidadesPorOrigen = 10,
            Descripcion = "Presentación",
            PorcentajeGanancia = 50m,
            StockMinimo = 0
        };
    }

    /// <summary>
    /// Edición del artículo; sin <paramref name="idsFuentes"/>, las fuentes deseadas son solo la principal (o ninguna).
    /// </summary>
    private static ActualizarArticuloDto EdicionDe(
        Articulo articulo,
        decimal costo,
        bool esServicio,
        int? idCatalogoProveedor = null,
        IReadOnlyList<int>? idsFuentes = null)
    {
        return new ActualizarArticuloDto
        {
            IdArticulo = articulo.Id,
            Descripcion = articulo.Descripcion,
            IdCategoria = articulo.IdCategoria,
            IdMarca = articulo.IdMarca,
            CostoReposicion = costo,
            PorcentajeGanancia = articulo.PorcentajeGanancia,
            StockActual = articulo.StockActual,
            StockMinimo = articulo.StockMinimo,
            AvisaStockBajo = true,
            EsServicio = esServicio,
            PrecioVenta = esServicio ? 100m : null,
            IdCatalogoProveedor = idCatalogoProveedor,
            IdsFuentes = idsFuentes ?? (idCatalogoProveedor is int id ? [id] : [])
        };
    }

    private static Categoria CategoriaConId(int id, string nombre)
    {
        var categoria = Categoria.Crear(nombre, 1);
        categoria.Id = id;
        return categoria;
    }

    private static Marca MarcaConId(int id, string nombre)
    {
        var marca = Marca.Crear(nombre);
        marca.Id = id;
        return marca;
    }

    [Fact]
    public async Task CrearArticuloAsync_ConflictoDeUnicidadDeCodigoConOtraTerminal_LanzaMensajeDeDuplicado()
    {
        // Arrange
        var dto = new CrearArticuloDto
        {
            CodigoBarras = "7791234567890",
            Descripcion = "Carrera",
            IdCategoria = 1,
            IdMarca = 1,
            CostoReposicion = 100m,
            PorcentajeGanancia = 20m,
            StockActual = 10,
            StockMinimo = 2,
            EsServicio = false
        };
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice IX_ARTICULOS_CodigoBarras")));

        // Act
        var act = () => _sut.CrearArticuloAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("*Ya existe un artículo activo con el código de barras '7791234567890'*");
    }

    [Fact]
    public async Task CrearArticuloAsync_ConflictoDeUnicidadDeFuenteConOtraTerminal_LanzaMensajeDeFuenteVinculada()
    {
        // Arrange
        var dto = new CrearArticuloDto
        {
            CodigoBarras = null,
            Descripcion = "Carrera",
            IdCategoria = 1,
            IdMarca = 1,
            CostoReposicion = 100m,
            PorcentajeGanancia = 20m,
            StockActual = 10,
            StockMinimo = 2,
            EsServicio = false
        };
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice IX_ARTICULOS_id_catalogo_proveedor")));

        // Act
        var act = () => _sut.CrearArticuloAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("*ítem de catálogo*vinculado a otro artículo*");
    }

    [Fact]
    public async Task CrearArticuloAsync_ConCodigosAdicionales_DebeGuardarlosConElArticulo()
    {
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var resultado = await _sut.CrearArticuloAsync(DtoConCodigos("779001", "779002"));

        resultado.CodigoBarras.Should().Be("779001");
        resultado.CodigosAdicionales.Should().Equal("779002");
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearArticuloAsync_CodigoAdicionalDeOtroArticulo_LanzaDomainExceptionSinGuardar()
    {
        var otro = new Articulo { Id = 9, CodigoBarras = "779002", Descripcion = "Goma" };
        _articuloRepository.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(llamada => new[] { otro }.Where(llamada.Arg<Expression<Func<Articulo, bool>>>().Compile()).ToList());

        var act = () => _sut.CrearArticuloAsync(DtoConCodigos("779001", "779002"));

        await act.Should().ThrowAsync<DomainException>().WithMessage("*'779002'*'Goma'*");
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static CrearArticuloDto DtoConCodigos(string principal, params string[] adicionales) => new()
    {
        CodigoBarras = principal,
        CodigosAdicionales = adicionales,
        Descripcion = "Lapicera",
        CostoReposicion = 100m,
        PorcentajeGanancia = 50m,
        StockActual = 1,
        StockMinimo = 0,
        EsServicio = false
    };
}
