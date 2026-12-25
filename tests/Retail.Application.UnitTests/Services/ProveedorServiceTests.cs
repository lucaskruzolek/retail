using Retail.Application.DTOs.Articulos;
using System.Linq.Expressions;
using FluentAssertions;
using FluentValidation;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Proveedores;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class ProveedorServiceTests
{
    private readonly IRepository<Proveedor> _proveedorRepoMock;
    private readonly ICatalogoProveedorQueryService _catalogoQueryMock;
    private readonly IRepository<Articulo> _articuloRepoMock;
    private readonly IUnitOfWork _unitOfWorkMock;
    private readonly IExcelCatalogParser _excelParserMock;
    private readonly IConfiguracionComercialService _configuracionComercialMock;
    private readonly IDiccionariosClasificacionQueryService _diccionariosMock;
    private readonly ProveedorService _service;

    public ProveedorServiceTests()
    {
        _proveedorRepoMock = Substitute.For<IRepository<Proveedor>>();
        _catalogoQueryMock = Substitute.For<ICatalogoProveedorQueryService>();
        _articuloRepoMock = Substitute.For<IRepository<Articulo>>();
        _unitOfWorkMock = Substitute.For<IUnitOfWork>();
        _excelParserMock = Substitute.For<IExcelCatalogParser>();
        _configuracionComercialMock = Substitute.For<IConfiguracionComercialService>();
        _configuracionComercialMock.ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>()).Returns(RedondeoPrecioEnum.EnteroMasCercano);
        _diccionariosMock = Substitute.For<IDiccionariosClasificacionQueryService>();
        ConDiccionarios();

        _service = new ProveedorService(
            _proveedorRepoMock,
            _catalogoQueryMock,
            _articuloRepoMock,
            _unitOfWorkMock,
            _excelParserMock,
            new CrearProveedorValidator(),
            new ActualizarProveedorValidator(),
            new MapeoColumnasValidator(),
            new IncorporarCatalogoArticulosValidator(),
            new ConsultaCatalogoProveedorValidator(),
            new CrearItemCatalogoValidator(),
            _configuracionComercialMock,
            _diccionariosMock
        );
    }

    [Fact]
    public async Task CrearProveedorAsync_ConDatosValidos_GuardaProveedorYRetornaDto()
    {
        // Arrange
        var dto = new CrearProveedorDto
        {
            RazonSocial = "Papelera Central",
            Cuit = "30-11223344-6",
            Telefono = "12345678",
            Email = "ventas@central.com"
        };

        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>());

        // Act
        var resultado = await _service.CrearProveedorAsync(dto);

        // Assert
        resultado.Should().NotBeNull();
        resultado.RazonSocial.Should().Be("Papelera Central");
        resultado.Cuit.Should().Be("30112233446"); // se guarda sin guiones

        await _proveedorRepoMock.Received(1).AddAsync(Arg.Is<Proveedor>(p =>
            p.RazonSocial == "Papelera Central" &&
            p.Cuit == "30112233446"
        ), Arg.Any<CancellationToken>());

        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearProveedorAsync_ConCuitDuplicado_LanzaDomainException()
    {
        // Arrange
        var dto = new CrearProveedorDto
        {
            RazonSocial = "Papelera Duplicada",
            Cuit = "30-11223344-6"
        };

        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>
            {
                Proveedor.Crear("Ya Existente", "30-11223344-6")
            });

        // Act
        var act = async () => await _service.CrearProveedorAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("*registrado con el CUIT*");
    }

    [Fact]
    public async Task CrearProveedorAsync_ConRecargo_LoGuardaYLoDevuelve()
    {
        // Arrange
        var dto = new CrearProveedorDto
        {
            RazonSocial = "Papelera Central",
            Cuit = "30-11223344-6",
            RecargoFacturaPorcentaje = 8m
        };

        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>());

        // Act
        var resultado = await _service.CrearProveedorAsync(dto);

        // Assert
        resultado.RecargoFacturaPorcentaje.Should().Be(8m);
        await _proveedorRepoMock.Received(1).AddAsync(
            Arg.Is<Proveedor>(p => p.RecargoFacturaPorcentaje == 8m),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarProveedorAsync_ConRecargo_ActualizaElRecargoDelProveedor()
    {
        // Arrange
        var proveedorExistente = ProveedoresDePrueba.ConId(5, Proveedor.Crear("Nombre Anterior", "30-99999999-5", recargoFacturaPorcentaje: 3m));

        _proveedorRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>())
            .Returns(proveedorExistente);

        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>());

        var dto = new ActualizarProveedorDto
        {
            IdProveedor = 5,
            RazonSocial = "Nombre Anterior",
            Cuit = "30-99999999-5",
            RecargoFacturaPorcentaje = 6.5m
        };

        // Act
        await _service.ActualizarProveedorAsync(dto);

        // Assert
        proveedorExistente.RecargoFacturaPorcentaje.Should().Be(6.5m);
    }

    [Fact]
    public async Task ActualizarProveedorAsync_ConDatosValidos_ActualizaProveedorYGuarda()
    {
        // Arrange
        var proveedorExistente = ProveedoresDePrueba.ConId(5, Proveedor.Crear("Nombre Anterior", "30-99999999-5"));

        _proveedorRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>())
            .Returns(proveedorExistente);

        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>());

        var dto = new ActualizarProveedorDto
        {
            IdProveedor = 5,
            RazonSocial = "Nombre Modificado",
            Cuit = "30-88888888-4",
            Telefono = "4567-8901",
            Email = "nuevo@email.com"
        };

        // Act
        await _service.ActualizarProveedorAsync(dto);

        // Assert
        proveedorExistente.RazonSocial.Should().Be("Nombre Modificado");
        proveedorExistente.Cuit.Should().Be("30888888884");
        proveedorExistente.Telefono.Should().Be("45678901");
        await _proveedorRepoMock.Received(1).UpdateAsync(proveedorExistente, Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EliminarProveedorAsync_ConIdValido_MarcaComoEliminado()
    {
        // Arrange
        var proveedor = ProveedoresDePrueba.ConId(3, Proveedor.Crear("Proveedor a Borrar", "33-33333333-9"));

        _proveedorRepoMock.GetByIdAsync(3, false, Arg.Any<CancellationToken>())
            .Returns(proveedor);

        // Act
        await _service.BajaProveedorAsync(3);

        // Assert
        proveedor.IsDeleted.Should().BeTrue();
        proveedor.DeletedAt.Should().NotBeNull();
        await _proveedorRepoMock.Received(1).UpdateAsync(proveedor, Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VincularArticuloACatalogoAsync_ArticuloSinPrincipal_LoHacePrincipalAunqueNoSePidaYRecalcula()
    {
        // Arrange
        var articulo = new Articulo
        {
            Id = 10,
            Descripcion = "Marcador Permanente Negro",
            CostoReposicion = 500m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 700m,
            StockActual = 10,
            StockMinimo = 2
        };

        var catalogo = new CatalogoProveedor
        {
            Id = 25,
            IdProveedor = 1,
            CodigoProveedor = "EDD-700",
            DescripcionProveedor = "Edding 700 Negro",
            CostoReposicion = 800m
        };

        _articuloRepoMock.GetByIdAsync(10, false, Arg.Any<CancellationToken>())
            .Returns(articulo);

        _catalogoQueryMock.ObtenerPorIdAsync(25, Arg.Any<CancellationToken>())
            .Returns(catalogo);

        // Act: sin principal, la primera fuente lo es aunque no se pida (J4)
        await _service.VincularArticuloACatalogoAsync(10, 25, comoPrincipal: false);

        // Assert
        catalogo.IdArticulo.Should().Be(10);
        articulo.IdCatalogoProveedor.Should().Be(25);
        articulo.CostoReposicion.Should().Be(800m);
        articulo.PrecioVenta.Should().Be(1120m); // 800 * 1.40 = 1120

        await _articuloRepoMock.Received(1).UpdateAsync(articulo, Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VincularArticuloACatalogoAsync_ArticuloConPrincipalSinPedirla_QuedaComoAdicionalSinTocarElCosto()
    {
        // Arrange
        var (articulo, _) = PrepararArticuloConPrincipal();
        var otraFuente = new CatalogoProveedor { Id = 26, IdProveedor = 2, CodigoProveedor = "MN-700", DescripcionProveedor = "Edding 700 (Norte)", CostoReposicion = 750m };
        PrepararArticulosParaVincular(articulo, otraFuente, new List<Articulo> { articulo });

        // Act
        await _service.VincularArticuloACatalogoAsync(10, 26, comoPrincipal: false);

        // Assert
        otraFuente.IdArticulo.Should().Be(10);
        articulo.IdCatalogoProveedor.Should().Be(25);
        articulo.CostoReposicion.Should().Be(800m);
        await _articuloRepoMock.DidNotReceive().UpdateAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VincularArticuloACatalogoAsync_ArticuloConPrincipalComoPrincipal_CambiaLaPrincipalYTomaSuCosto()
    {
        // Arrange
        var (articulo, anterior) = PrepararArticuloConPrincipal();
        var nueva = new CatalogoProveedor { Id = 26, IdProveedor = 2, CodigoProveedor = "MN-700", DescripcionProveedor = "Edding 700 (Norte)", CostoReposicion = 750m };
        PrepararArticulosParaVincular(articulo, nueva, new List<Articulo> { articulo });

        // Act
        await _service.VincularArticuloACatalogoAsync(10, 26, comoPrincipal: true);

        // Assert: la anterior sigue siendo fuente (J2-a también vale acá)
        articulo.IdCatalogoProveedor.Should().Be(26);
        articulo.CostoReposicion.Should().Be(750m);
        anterior.EsFuenteDe(articulo).Should().BeTrue();
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- Desvincular una fuente (J5) ----------

    [Fact]
    public async Task DesvincularFuenteAsync_FuentePrincipal_LiberaElItemYDejaElArticuloSinPrincipal()
    {
        // Arrange
        var (articulo, principal) = PrepararArticuloConPrincipal();
        _catalogoQueryMock.ObtenerPorIdAsync(25, Arg.Any<CancellationToken>()).Returns(principal);
        _articuloRepoMock.GetByIdAsync(10, false, Arg.Any<CancellationToken>()).Returns(articulo);

        // Act
        await _service.DesvincularFuenteAsync(25);

        // Assert: conserva el último costo; no se elige otra principal sola
        principal.EstaVinculado.Should().BeFalse();
        articulo.IdCatalogoProveedor.Should().BeNull();
        articulo.CostoReposicion.Should().Be(800m);
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DesvincularFuenteAsync_FuenteAdicional_LiberaElItemSinTocarLaPrincipal()
    {
        // Arrange
        var (articulo, _) = PrepararArticuloConPrincipal();
        var adicional = new CatalogoProveedor { Id = 26, IdProveedor = 2, CodigoProveedor = "MN-700", DescripcionProveedor = "Edding 700 (Norte)", CostoReposicion = 750m };
        adicional.AsignarArticulo(articulo);
        _catalogoQueryMock.ObtenerPorIdAsync(26, Arg.Any<CancellationToken>()).Returns(adicional);
        _articuloRepoMock.GetByIdAsync(10, false, Arg.Any<CancellationToken>()).Returns(articulo);

        // Act
        await _service.DesvincularFuenteAsync(26);

        // Assert
        adicional.EstaVinculado.Should().BeFalse();
        articulo.IdCatalogoProveedor.Should().Be(25);
        await _articuloRepoMock.DidNotReceive().UpdateAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DesvincularFuenteAsync_ItemInexistente_LanzaDomainExceptionSinGuardar()
    {
        var accion = () => _service.DesvincularFuenteAsync(999);

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*999*");
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Artículo 10 con el ítem 25 (costo 800) como fuente y principal, armado con las operaciones del dominio.
    /// </summary>
    private static (Articulo Articulo, CatalogoProveedor Principal) PrepararArticuloConPrincipal()
    {
        var articulo = new Articulo { Id = 10, Descripcion = "Marcador Edding 700", CostoReposicion = 500m, PorcentajeGanancia = 40m };
        var principal = new CatalogoProveedor { Id = 25, IdProveedor = 1, CodigoProveedor = "EDD-700", DescripcionProveedor = "Edding 700", CostoReposicion = 800m };
        principal.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(principal, RedondeoPrecioEnum.EnteroMasCercano);
        return (articulo, principal);
    }

    [Fact]
    public async Task ListarItemsCatalogoAsync_DelegaPaginacionAlServicioDeConsulta()
    {
        // Arrange
        var paginadoEsperado = new CatalogoPaginadoDto
        {
            Items = new List<CatalogoProveedorDto>
            {
                new()
                {
                    Id = 1,
                    IdProveedor = 2,
                    CodigoProveedor = "A1",
                    DescripcionProveedor = "Prod A1",
                    CostoReposicion = 100m,
                    FechaActualizacion = DateTime.UtcNow
                }
            },
            TotalRegistros = 1,
            PaginaActual = 1,
            TamanoPagina = 50
        };

        var consulta = new ConsultaCatalogoProveedorDto
        {
            IdProveedor = 2,
            TerminoBusqueda = "A1",
            EstadoVinculacion = EstadoVinculacionCatalogoEnum.Todos,
            Pagina = 1,
            TamañoPagina = 50
        };

        _catalogoQueryMock.ObtenerCatalogoPaginadoAsync(consulta, Arg.Any<CancellationToken>())
            .Returns(paginadoEsperado);

        // Act
        var resultado = await _service.ListarItemsCatalogoAsync(consulta);

        // Assert
        resultado.Should().BeEquivalentTo(paginadoEsperado);
        await _catalogoQueryMock.Received(1).ObtenerCatalogoPaginadoAsync(consulta, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IncorporarArticulosATiendaAsync_ConPorcentajesIndividuales_CalculaPrecioCorrectoPorItem()
    {
        // Arrange
        var catalogos = new List<CatalogoProveedor>
        {
            new()
            {
                Id = 1,
                IdProveedor = 5,
                CodigoProveedor = "P1",
                DescripcionProveedor = "Prod 1",
                CostoReposicion = 1000m
            },
            new()
            {
                Id = 2,
                IdProveedor = 5,
                CodigoProveedor = "P2",
                DescripcionProveedor = "Prod 2",
                CostoReposicion = 2000m
            }
        };

        _catalogoQueryMock.ObtenerPorIdsAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(catalogos);

        var dto = new IncorporarCatalogoArticulosDto
        {
            Items = new List<ItemIncorporacionArticuloDto>
            {
                new() { IdCatalogo = 1, PorcentajeGanancia = 50m },
                new() { IdCatalogo = 2, PorcentajeGanancia = 25m }
            }
        };

        _articuloRepoMock.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Articulo>());

        var articulosAgregados = new List<Articulo>();
        await _articuloRepoMock.AddAsync(Arg.Do<Articulo>(a => articulosAgregados.Add(a)), Arg.Any<CancellationToken>());

        // Act
        await _service.IncorporarArticulosATiendaAsync(dto);

        // Assert
        articulosAgregados.Should().HaveCount(2);
        var art1 = articulosAgregados.First(a => a.IdCatalogoProveedor == 1);
        art1.PorcentajeGanancia.Should().Be(50m);
        art1.PrecioVenta.Should().Be(1500m); // 1000 * 1.50 = 1500

        var art2 = articulosAgregados.First(a => a.IdCatalogoProveedor == 2);
        art2.PorcentajeGanancia.Should().Be(25m);
        art2.PrecioVenta.Should().Be(2500m); // 2000 * 1.25 = 2500

        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task IncorporarArticulosATiendaAsync_ConPrecioManual_GuardaElPrecioTalCualYDerivaElMarkup()
    {
        // Arrange: costo 833, el usuario fija $1003 (no es múltiplo de nada: la política de redondeo no debe tocarlo).
        var catalogos = new List<CatalogoProveedor>
        {
            new() { Id = 1, IdProveedor = 5, CodigoProveedor = "P1", DescripcionProveedor = "Prod 1", CostoReposicion = 833m },
            new() { Id = 2, IdProveedor = 5, CodigoProveedor = "P2", DescripcionProveedor = "Prod 2", CostoReposicion = 1000m }
        };

        _catalogoQueryMock.ObtenerPorIdsAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(catalogos);

        var dto = new IncorporarCatalogoArticulosDto
        {
            Items = new List<ItemIncorporacionArticuloDto>
            {
                new() { IdCatalogo = 1, PorcentajeGanancia = 40m, PrecioVentaManual = 1003m },
                new() { IdCatalogo = 2, PorcentajeGanancia = 40m }
            }
        };

        var articulosAgregados = new List<Articulo>();
        await _articuloRepoMock.AddAsync(Arg.Do<Articulo>(a => articulosAgregados.Add(a)), Arg.Any<CancellationToken>());

        // Act
        await _service.IncorporarArticulosATiendaAsync(dto);

        // Assert
        var manual = articulosAgregados.First(a => a.IdCatalogoProveedor == 1);
        manual.PrecioVenta.Should().Be(1003m);
        manual.PorcentajeGanancia.Should().Be(Articulo.CalcularPorcentajeGanancia(833m, 1003m));

        var calculado = articulosAgregados.First(a => a.IdCatalogoProveedor == 2);
        calculado.PorcentajeGanancia.Should().Be(40m);
        calculado.PrecioVenta.Should().Be(1400m);
    }

    [Fact]
    public async Task IncorporarArticulosATiendaAsync_ConPrecioManualMenorAlCosto_LanzaDomainExceptionSinGuardar()
    {
        var catalogos = new List<CatalogoProveedor>
        {
            new() { Id = 1, IdProveedor = 5, CodigoProveedor = "P1", DescripcionProveedor = "Prod 1", CostoReposicion = 1000m }
        };

        _catalogoQueryMock.ObtenerPorIdsAsync(Arg.Any<IReadOnlyList<int>>(), Arg.Any<CancellationToken>())
            .Returns(catalogos);

        var dto = new IncorporarCatalogoArticulosDto
        {
            Items = new List<ItemIncorporacionArticuloDto>
            {
                new() { IdCatalogo = 1, PorcentajeGanancia = 40m, PrecioVentaManual = 999m }
            }
        };

        var accion = () => _service.IncorporarArticulosATiendaAsync(dto);

        await accion.Should().ThrowAsync<DomainException>();
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportarPlanillaProveedorAsync_SegunLaPreferencia_InformaClasificaCatalogoEnElResultado(bool clasifica)
    {
        // Arrange (M-79): la página del explorador decide clasificar a partir de este valor.
        PrepararImportacion(new List<ItemCatalogoImportadoDto> { Fila("NUEVO") });

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo() with { ClasificarCatalogo = clasifica });

        // Assert
        resultado.ClasificaCatalogo.Should().Be(clasifica);
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_Exitosa_RecuerdaElFormatoEnElProveedor()
    {
        // Arrange (FP-4)
        PrepararImportacion(new List<ItemCatalogoImportadoDto> { Fila("NUEVO") });
        Proveedor? guardado = null;
        await _proveedorRepoMock.UpdateAsync(Arg.Do<Proveedor>(p => guardado = p), Arg.Any<CancellationToken>());
        var mapeo = Mapeo() with { ColumnaCodigoBarras = "EAN", ColumnaMarca = " Marca ", FilaEncabezado = 4 };

        // Act
        await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), mapeo);

        // Assert
        var formato = guardado.Should().NotBeNull().And.Subject.As<Proveedor>().FormatoPlanilla;
        formato.Should().NotBeNull();
        (formato!.ColumnaCodigo, formato.ColumnaDescripcion, formato.ColumnaPrecioCosto).Should().Be(("A", "B", "C"));
        (formato.ColumnaCodigoBarras, formato.ColumnaRubro, formato.ColumnaCategoria, formato.ColumnaMarca)
            .Should().Be(("EAN", null, null, "Marca"));
        formato.FilaEncabezado.Should().Be(4);
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ParserFalla_NoGuardaNada()
    {
        // Arrange (FP-4): solo se recuerda un formato que funcionó.
        _proveedorRepoMock.GetByIdAsync(1, false, Arg.Any<CancellationToken>())
            .Returns(ProveedoresDePrueba.ConId(1, Proveedor.Crear("Distribuidora Mayorista", "30712345671")));
        _excelParserMock.ParsearCatalogoAsync(Arg.Any<Stream>(), Arg.Any<MapeoColumnasDto>(), Arg.Any<IProgress<int>?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("No se encontró la columna."));

        // Act
        var act = () => _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        await act.Should().ThrowAsync<DomainException>();
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConClasificacionDelProveedor_LaGuardaEnElItemNuevoYEnElExistente()
    {
        // Arrange (Track 6.6, M-12)
        var existente = new CatalogoProveedor { Id = 7, IdProveedor = 1, CodigoProveedor = "VIEJO", DescripcionProveedor = "Viejo", CostoReposicion = 10m };
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto>
            {
                Fila("NUEVO") with { RubroProveedor = "Escolar", CategoriaProveedor = "Cuadernos T/D", MarcaProveedor = "Rivadavia" },
                Fila("VIEJO", precio: 20m) with { RubroProveedor = "Oficina", MarcaProveedor = "Filgo" }
            },
            new Dictionary<string, CatalogoProveedor> { ["VIEJO"] = existente });

        var agregados = new List<CatalogoProveedor>();
        await _catalogoQueryMock.AgregarAsync(Arg.Do<CatalogoProveedor>(c => agregados.Add(c)), Arg.Any<CancellationToken>());

        // Act
        await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        var nuevo = agregados.Should().ContainSingle().Subject;
        (nuevo.RubroProveedor, nuevo.CategoriaProveedor, nuevo.MarcaProveedor).Should().Be(("Escolar", "Cuadernos T/D", "Rivadavia"));
        (existente.RubroProveedor, existente.CategoriaProveedor, existente.MarcaProveedor).Should().Be(("Oficina", null, "Filgo"));
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConTextoDeClasificacionExcedido_ReportaLaFilaYNoCreaElItem()
    {
        // Arrange
        PrepararImportacion(new List<ItemCatalogoImportadoDto>
        {
            Fila("LARGO") with { CategoriaProveedor = new string('A', 101) },
            Fila("OK-1")
        });

        var agregados = new List<CatalogoProveedor>();
        await _catalogoQueryMock.AgregarAsync(Arg.Do<CatalogoProveedor>(c => agregados.Add(c)), Arg.Any<CancellationToken>());

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        agregados.Should().ContainSingle().Which.CodigoProveedor.Should().Be("OK-1");
        resultado.ErroresDetalle.Should().ContainSingle(e => e.StartsWith("Fila 2:") && e.Contains("categoría del proveedor"));
    }

    private static (CatalogoProveedor Catalogo, Articulo Articulo) PrepararArticuloVinculado(int id, string codigo, decimal costo)
    {
        var catalogo = new CatalogoProveedor { Id = id, IdProveedor = 1, CodigoProveedor = codigo, DescripcionProveedor = codigo, CostoReposicion = costo };
        var articulo = new Articulo { Id = id, Descripcion = codigo, CatalogoProveedor = catalogo, CostoReposicion = costo, PorcentajeGanancia = 50m };
        catalogo.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(catalogo, RedondeoPrecioEnum.EnteroMasCercano);
        return (catalogo, articulo);
    }

    private static ItemCatalogoImportadoDto Fila(string codigo, string descripcion = "Producto", decimal precio = 100m, string? codigoBarras = null)
    {
        return new ItemCatalogoImportadoDto
        {
            NumeroFila = 0, // PrepararImportacion asigna el número de fila real
            CodigoProveedor = codigo,
            Descripcion = descripcion,
            PrecioCosto = precio,
            CodigoBarras = codigoBarras
        };
    }

    /// <summary>
    /// Simula lo que entrega el parser para una planilla con el encabezado en la fila 1:
    /// la primera fila de datos es la 2, la segunda la 3, y así sucesivamente.
    /// </summary>
    private void PrepararImportacion(
        IReadOnlyList<ItemCatalogoImportadoDto> filas,
        Dictionary<string, CatalogoProveedor>? catalogosExistentes = null,
        List<Articulo>? articulosVinculados = null,
        IReadOnlyList<string>? filasDescartadasPorParser = null)
    {
        _proveedorRepoMock.GetByIdAsync(1, false, Arg.Any<CancellationToken>())
            .Returns(ProveedoresDePrueba.ConId(1, Proveedor.Crear("Distribuidora Mayorista", "30712345671")));

        var parseo = new ResultadoParseoCatalogoDto
        {
            Items = filas.Select((fila, indice) => fila with { NumeroFila = indice + 2 }).ToList(),
            FilasDescartadas = filasDescartadasPorParser ?? Array.Empty<string>()
        };

        _excelParserMock.ParsearCatalogoAsync(Arg.Any<Stream>(), Arg.Any<MapeoColumnasDto>(), Arg.Any<IProgress<int>?>(), Arg.Any<CancellationToken>())
            .Returns(parseo);

        _articuloRepoMock.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(articulosVinculados ?? new List<Articulo>());

        _catalogoQueryMock.ObtenerMapaPorCodigosProveedorAsync(1, Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(catalogosExistentes ?? new Dictionary<string, CatalogoProveedor>());
    }

    private static MapeoColumnasDto Mapeo()
    {
        return new MapeoColumnasDto
        {
            IdProveedor = 1,
            ColumnaCodigo = "A",
            ColumnaDescripcion = "B",
            ColumnaPrecioCosto = "C"
        };
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConCodigosDuplicadosPorMayusculasOEspacios_ConservaPrimeraYReportaError()
    {
        // Arrange
        PrepararImportacion(new List<ItemCatalogoImportadoDto>
        {
            Fila("ABC-1"),
            Fila("abc-1 "),
            Fila(" ABC-1"),
            Fila("XYZ-9")
        });

        var agregados = new List<CatalogoProveedor>();
        await _catalogoQueryMock.AgregarAsync(Arg.Do<CatalogoProveedor>(c => agregados.Add(c)), Arg.Any<CancellationToken>());

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        agregados.Select(c => c.CodigoProveedor).Should().Equal("ABC-1", "XYZ-9");
        resultado.NuevosRegistros.Should().Be(2);
        resultado.FilasConError.Should().Be(2);
        resultado.ErroresDetalle.Should().HaveCount(2);
        resultado.ErroresDetalle[0].Should().Contain("Fila 3").And.Contain("duplicado");
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConCodigoODescripcionExcedidos_ReportaErrorSinAbortarElResto()
    {
        // Arrange
        PrepararImportacion(new List<ItemCatalogoImportadoDto>
        {
            Fila(new string('C', 51)),
            Fila("OK-1", new string('D', 201)),
            Fila("OK-2", "Descripción válida", 50m, new string('9', 51)),
            Fila("OK-3")
        });

        var agregados = new List<CatalogoProveedor>();
        await _catalogoQueryMock.AgregarAsync(Arg.Do<CatalogoProveedor>(c => agregados.Add(c)), Arg.Any<CancellationToken>());

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        agregados.Should().ContainSingle().Which.CodigoProveedor.Should().Be("OK-3");
        resultado.FilasConError.Should().Be(3);
        resultado.ErroresDetalle.Should().Contain(e => e.StartsWith("Fila 2:") && e.Contains("50"));
        resultado.ErroresDetalle.Should().Contain(e => e.StartsWith("Fila 3:") && e.Contains("200"));
        resultado.ErroresDetalle.Should().Contain(e => e.StartsWith("Fila 4:") && e.Contains("código de barras"));
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_CanceladaAMitadDelLote_DescartaLosCambiosYNoGuarda()
    {
        // Arrange: el usuario cancela mientras se procesa la fila 2; las filas 1 y 2 ya quedaron en el contexto
        PrepararImportacion(new List<ItemCatalogoImportadoDto> { Fila("A-1"), Fila("A-2"), Fila("A-3") });

        using var cancelacion = new CancellationTokenSource();
        int agregados = 0;
        await _catalogoQueryMock.AgregarAsync(
            Arg.Do<CatalogoProveedor>(_ =>
            {
                agregados++;
                if (agregados == 2)
                {
                    cancelacion.Cancel();
                }
            }),
            Arg.Any<CancellationToken>());

        // Act
        var act = () => _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo(), cancellationToken: cancelacion.Token);

        // Assert: sin el descarte, media planilla se guardaría con la próxima operación de la pantalla
        await act.Should().ThrowAsync<OperationCanceledException>();
        agregados.Should().Be(2);
        _unitOfWorkMock.Received(1).DescartarCambios();
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConCodigoExistenteEnOtraCapitalizacion_ActualizaSinCrearDuplicado()
    {
        // Arrange
        var existente = new CatalogoProveedor { Id = 7, IdProveedor = 1, CodigoProveedor = "ABC-1", DescripcionProveedor = "Viejo", CostoReposicion = 10m };
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila(" abc-1 ", "Nuevo", 99m) },
            new Dictionary<string, CatalogoProveedor> { ["ABC-1"] = existente });

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        existente.CostoReposicion.Should().Be(99m);
        resultado.NuevosRegistros.Should().Be(0);
        resultado.FilasConError.Should().Be(0);
        await _catalogoQueryMock.DidNotReceive().AgregarAsync(Arg.Any<CatalogoProveedor>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConDosArticulosVinculadosAlMismoCatalogo_ActualizaAmbosSinFallar()
    {
        // Arrange
        var existente = new CatalogoProveedor { Id = 7, IdProveedor = 1, CodigoProveedor = "ABC-1", DescripcionProveedor = "Viejo", CostoReposicion = 10m };
        var articuloA = ConPrincipal(new Articulo { Id = 1, Descripcion = "A", CostoReposicion = 10m, PorcentajeGanancia = 50m, PrecioVenta = 15m }, 7);
        var articuloB = ConPrincipal(new Articulo { Id = 2, Descripcion = "B", CostoReposicion = 10m, PorcentajeGanancia = 100m, PrecioVenta = 20m }, 7);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("ABC-1", "Nuevo", 100m) },
            new Dictionary<string, CatalogoProveedor> { ["ABC-1"] = existente },
            new List<Articulo> { articuloA, articuloB });

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        resultado.PreciosActualizados.Should().Be(2);
        articuloA.PrecioVenta.Should().Be(150m);
        articuloB.PrecioVenta.Should().Be(200m);
    }

    [Fact]
    public async Task IncorporarArticulosATiendaAsync_ConCatalogoYaVinculado_NoCreaArticuloDuplicado()
    {
        // Arrange
        var catalogos = new List<CatalogoProveedor>
        {
            new() { Id = 1, IdProveedor = 5, CodigoProveedor = "P1", DescripcionProveedor = "Prod 1", CostoReposicion = 1000m },
            new() { Id = 2, IdProveedor = 5, CodigoProveedor = "P2", DescripcionProveedor = "Prod 2", CostoReposicion = 2000m }
        };

        _catalogoQueryMock.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(catalogos);

        // El ítem 1 ya es fuente (principal o adicional) de un artículo de la tienda (J6).
        catalogos[0].AsignarArticulo(new Articulo { Id = 99, Descripcion = "Ya existe" });

        var dto = new IncorporarCatalogoArticulosDto
        {
            Items = new List<ItemIncorporacionArticuloDto>
            {
                new() { IdCatalogo = 1, PorcentajeGanancia = 50m },
                new() { IdCatalogo = 2, PorcentajeGanancia = 25m }
            }
        };

        var agregados = new List<Articulo>();
        await _articuloRepoMock.AddAsync(Arg.Do<Articulo>(a => agregados.Add(a)), Arg.Any<CancellationToken>());

        // Act
        var resultado = await _service.IncorporarArticulosATiendaAsync(dto);

        // Assert
        var nuevo = agregados.Should().ContainSingle().Subject;
        nuevo.IdCatalogoProveedor.Should().Be(2);
        catalogos[1].EsFuenteDe(nuevo).Should().BeTrue();
        resultado.Incorporados.Should().Be(1);
        resultado.OmitidosYaVinculados.Should().Be(1);
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConFilasDescartadasPorElParser_LasIncluyeEnErroresDetalle()
    {
        // Arrange
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("OK-1") },
            filasDescartadasPorParser: new List<string> { "Fila 7: el precio 'abc' no es un importe válido." });

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        resultado.NuevosRegistros.Should().Be(1);
        resultado.FilasConError.Should().Be(1);
        resultado.ErroresDetalle.Should().ContainSingle().Which.Should().StartWith("Fila 7:");
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConCostoIgualAlDelArticulo_NoCuentaPrecioActualizadoNiLoModifica()
    {
        // Arrange: el artículo ya tiene el costo que trae la planilla
        var existente = new CatalogoProveedor { Id = 7, IdProveedor = 1, CodigoProveedor = "ABC-1", DescripcionProveedor = "Viejo", CostoReposicion = 100m };
        var articulo = ConPrincipal(new Articulo { Id = 1, Descripcion = "A", CostoReposicion = 100m, PorcentajeGanancia = 50m, PrecioVenta = 150m }, 7);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("ABC-1", "Nuevo", 100m) },
            new Dictionary<string, CatalogoProveedor> { ["ABC-1"] = existente },
            new List<Articulo> { articulo });

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        resultado.PreciosActualizados.Should().Be(0);
        articulo.PrecioVenta.Should().Be(150m);
        await _articuloRepoMock.DidNotReceive().UpdateAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConCostoDistintoSoloEnUnArticulo_CuentaSoloEseArticulo()
    {
        // Arrange: el artículo B fue editado a mano y ya tiene el costo nuevo; el A no
        var existente = new CatalogoProveedor { Id = 7, IdProveedor = 1, CodigoProveedor = "ABC-1", DescripcionProveedor = "Viejo", CostoReposicion = 10m };
        var articuloA = ConPrincipal(new Articulo { Id = 1, Descripcion = "A", CostoReposicion = 10m, PorcentajeGanancia = 50m, PrecioVenta = 15m }, 7);
        var articuloB = ConPrincipal(new Articulo { Id = 2, Descripcion = "B", CostoReposicion = 100m, PorcentajeGanancia = 50m, PrecioVenta = 150m }, 7);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("ABC-1", "Nuevo", 100m) },
            new Dictionary<string, CatalogoProveedor> { ["ABC-1"] = existente },
            new List<Articulo> { articuloA, articuloB });

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        resultado.PreciosActualizados.Should().Be(1);
        articuloA.PrecioVenta.Should().Be(150m);
        await _articuloRepoMock.Received(1).UpdateAsync(articuloA, Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Configura el repositorio para que evalúe en memoria el predicado que recibe. Así el test verifica
    /// la condición del filtro (no solo que se llamó a FindAsync), aunque no su traducción a SQL.
    /// </summary>
    private void PrepararArticulosParaVincular(Articulo articulo, CatalogoProveedor catalogo, List<Articulo> articulosEnTienda)
    {
        _articuloRepoMock.GetByIdAsync(articulo.Id, false, Arg.Any<CancellationToken>())
            .Returns(articulo);

        _catalogoQueryMock.ObtenerPorIdAsync(catalogo.Id, Arg.Any<CancellationToken>())
            .Returns(catalogo);

        _articuloRepoMock.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(llamada => articulosEnTienda
                .Where(llamada.Arg<Expression<Func<Articulo, bool>>>().Compile())
                .ToList());
    }

    [Fact]
    public async Task VincularArticuloACatalogoAsync_ConCatalogoVinculadoAOtroArticulo_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        var catalogo = new CatalogoProveedor { Id = 25, IdProveedor = 1, CodigoProveedor = "EDD-700", DescripcionProveedor = "Edding 700", CostoReposicion = 800m };
        var duenio = new Articulo { Id = 5, Descripcion = "Marcador Edding" };
        catalogo.AsignarArticulo(duenio);
        var articulo = new Articulo { Id = 10, Descripcion = "Marcador Permanente Negro", CostoReposicion = 500m, PorcentajeGanancia = 40m };
        PrepararArticulosParaVincular(articulo, catalogo, new List<Articulo> { duenio, articulo });
        _articuloRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>()).Returns(duenio);

        // Act
        var accion = () => _service.VincularArticuloACatalogoAsync(10, 25, comoPrincipal: true);

        // Assert
        await accion.Should().ThrowAsync<DomainException>()
            .WithMessage("*EDD-700*Marcador Edding*");
        articulo.IdCatalogoProveedor.Should().BeNull();
        catalogo.IdArticulo.Should().Be(5);
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VincularArticuloACatalogoAsync_RevinculandoElMismoArticulo_ActualizaSinError()
    {
        // Arrange: el ítem ya es la principal del mismo artículo y la planilla cambió su costo después
        var (articulo, catalogo) = PrepararArticuloConPrincipal();
        catalogo.ActualizarPrecio(900m);
        PrepararArticulosParaVincular(articulo, catalogo, new List<Articulo> { articulo });

        // Act
        await _service.VincularArticuloACatalogoAsync(10, 25, comoPrincipal: true);

        // Assert
        articulo.CostoReposicion.Should().Be(900m);
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ---------- Propagación a presentaciones derivadas (RF-21) ----------

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_CambiaCostoDelOrigen_PropagaAlDerivadoYLoCuenta()
    {
        // Arrange
        var (catalogo, origen, derivado) = PrepararPackConPresentacion(costo: 1000m, unidadesPorOrigen: 100);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("SOB-100", "Sobre manila x100", 2000m) },
            new Dictionary<string, CatalogoProveedor> { ["SOB-100"] = catalogo });
        EvaluarPredicadosSobre(origen, derivado);

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        origen.CostoReposicion.Should().Be(2000m);
        derivado.CostoReposicion.Should().Be(20m);
        derivado.PrecioVenta.Should().Be(30m);
        resultado.PreciosActualizados.Should().Be(2);
        await _articuloRepoMock.Received(1).UpdateAsync(derivado, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConNuevosYCambiosDeCosto_InformaElDetalleDeCadaUno()
    {
        // Arrange: un ítem nuevo, un pack que duplica su costo con su presentación y un artículo sin cambios
        var (catalogo, origen, derivado) = PrepararPackConPresentacion(costo: 1000m, unidadesPorOrigen: 100);
        var (catalogoIgual, articuloIgual) = PrepararArticuloVinculado(3, "IGUAL", costo: 300m);
        var (precioOrigen, precioDerivado) = (origen.PrecioVenta, derivado.PrecioVenta);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto>
            {
                Fila("SOB-100", "Sobre manila x100", 2000m),
                Fila("IGUAL", precio: 300m),
                Fila("NUEVO", "Regla 30 cm", 450m)
            },
            new Dictionary<string, CatalogoProveedor> { ["SOB-100"] = catalogo, ["IGUAL"] = catalogoIgual });
        EvaluarPredicadosSobre(origen, derivado, articuloIgual);

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        resultado.NuevosDetalle.Should().Equal(
            new ItemNuevoImportadoDto { CodigoProveedor = "NUEVO", Descripcion = "Regla 30 cm", Costo = 450m });
        resultado.PreciosDetalle.Should().Equal(
            new CambioPrecioImportadoDto
            {
                CodigoProveedor = "SOB-100",
                Descripcion = "Sobre manila (pack)",
                CostoAnterior = 1000m,
                CostoNuevo = 2000m,
                PrecioVentaAnterior = precioOrigen,
                PrecioVentaNuevo = 2800m
            },
            new CambioPrecioImportadoDto
            {
                CodigoProveedor = "SOB-100",
                Descripcion = "Sobre manila (unidad)",
                CostoAnterior = 10m,
                CostoNuevo = 20m,
                PrecioVentaAnterior = precioDerivado,
                PrecioVentaNuevo = 30m
            });
        resultado.PreciosDetalle.Should().OnlyContain(c => c.VariacionCosto == 100m);
    }

    [Fact]
    public void VariacionCosto_SinCostoAnterior_EsNula()
    {
        var cambio = new CambioPrecioImportadoDto
        {
            CodigoProveedor = "A-1",
            Descripcion = "Regla",
            CostoAnterior = 0m,
            CostoNuevo = 100m,
            PrecioVentaAnterior = 0m,
            PrecioVentaNuevo = 150m
        };

        cambio.VariacionCosto.Should().BeNull();
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConVariasFilas_LeeLaPoliticaDeRedondeoUnaSolaVez()
    {
        // Arrange: tres filas con ítems existentes vinculados a artículos cuyo costo cambia
        var (catalogoA, articuloA) = PrepararArticuloVinculado(1, "A-1", costo: 100m);
        var (catalogoB, articuloB) = PrepararArticuloVinculado(2, "B-2", costo: 200m);
        var (catalogoC, articuloC) = PrepararArticuloVinculado(3, "C-3", costo: 300m);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("A-1", precio: 110m), Fila("B-2", precio: 220m), Fila("C-3", precio: 330m) },
            new Dictionary<string, CatalogoProveedor> { ["A-1"] = catalogoA, ["B-2"] = catalogoB, ["C-3"] = catalogoC },
            new List<Articulo> { articuloA, articuloB, articuloC });
        EvaluarPredicadosSobre(articuloA, articuloB, articuloC);

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert: la política se lee antes del bucle, no por fila (D-38)
        resultado.PreciosActualizados.Should().Be(3);
        await _configuracionComercialMock.Received(1).ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_CostoDelOrigenSinCambios_NoTocaDerivados()
    {
        // Arrange: el costo del derivado se editó a mano y se respeta mientras el origen no cambie
        var (catalogo, origen, derivado) = PrepararPackConPresentacion(costo: 1000m, unidadesPorOrigen: 100);
        derivado.ActualizarCostoYRecalcularPrecio(12m, RedondeoPrecioEnum.EnteroMasCercano);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("SOB-100", "Sobre manila x100", 1000m) },
            new Dictionary<string, CatalogoProveedor> { ["SOB-100"] = catalogo });
        EvaluarPredicadosSobre(origen, derivado);

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        derivado.CostoReposicion.Should().Be(12m);
        resultado.PreciosActualizados.Should().Be(0);
        await _articuloRepoMock.DidNotReceive().UpdateAsync(Arg.Any<Articulo>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_CostoDelDerivadoIgualTrasRedondear_CuentaSoloElOrigen()
    {
        // Arrange: 45 / 1000 y 45,20 / 1000 redondean a 0,05
        var (catalogo, origen, derivado) = PrepararPackConPresentacion(costo: 45m, unidadesPorOrigen: 1000);
        PrepararImportacion(
            new List<ItemCatalogoImportadoDto> { Fila("SOB-100", "Sobre manila x1000", 45.20m) },
            new Dictionary<string, CatalogoProveedor> { ["SOB-100"] = catalogo });
        EvaluarPredicadosSobre(origen, derivado);

        // Act
        var resultado = await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        // Assert
        derivado.CostoReposicion.Should().Be(0.05m);
        resultado.PreciosActualizados.Should().Be(1);
        await _articuloRepoMock.DidNotReceive().UpdateAsync(derivado, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VincularArticuloACatalogoAsync_OrigenConPresentaciones_PropagaElCosto()
    {
        // Arrange
        var catalogo = new CatalogoProveedor { Id = 25, IdProveedor = 1, CodigoProveedor = "EDD-700", DescripcionProveedor = "Edding 700 x10", CostoReposicion = 800m };
        var articulo = new Articulo { Id = 10, Descripcion = "Marcador Edding (caja x10)", CostoReposicion = 500m, PorcentajeGanancia = 40m };
        var unidad = new Articulo { Id = 11, Descripcion = "Marcador Edding (unidad)", PorcentajeGanancia = 50m };
        unidad.DefinirComoPresentacionDe(articulo, 10, RedondeoPrecioEnum.EnteroMasCercano);
        PrepararArticulosParaVincular(articulo, catalogo, new List<Articulo> { articulo, unidad });

        // Act
        await _service.VincularArticuloACatalogoAsync(10, 25, comoPrincipal: false);

        // Assert
        unidad.CostoReposicion.Should().Be(80m);
        unidad.PrecioVenta.Should().Be(120m);
        await _articuloRepoMock.Received(1).UpdateAsync(unidad, Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Un artículo de compra (pack) vinculado al renglón "SOB-100" del proveedor 1, con una presentación derivada.
    /// Las navegaciones quedan cargadas para que los predicados de la importación se puedan evaluar en memoria.
    /// </summary>
    private static (CatalogoProveedor Catalogo, Articulo Origen, Articulo Derivado) PrepararPackConPresentacion(
        decimal costo,
        int unidadesPorOrigen)
    {
        var catalogo = new CatalogoProveedor { Id = 7, IdProveedor = 1, CodigoProveedor = "SOB-100", DescripcionProveedor = "Sobre manila", CostoReposicion = costo };
        var origen = new Articulo
        {
            Id = 1,
            Descripcion = "Sobre manila (pack)",
            CatalogoProveedor = catalogo,
            CostoReposicion = costo,
            PorcentajeGanancia = 40m
        };
        catalogo.AsignarArticulo(origen);
        origen.MarcarFuentePrincipal(catalogo, RedondeoPrecioEnum.EnteroMasCercano);
        var derivado = new Articulo { Id = 2, Descripcion = "Sobre manila (unidad)", PorcentajeGanancia = 50m };
        derivado.DefinirComoPresentacionDe(origen, unidadesPorOrigen, RedondeoPrecioEnum.EnteroMasCercano);

        return (catalogo, origen, derivado);
    }

    /// <summary>
    /// Hace del ítem <paramref name="idCatalogo"/> la fuente principal del artículo con las operaciones del dominio y
    /// el mismo costo que ya tiene el artículo. Cada llamada usa su propia instancia del ítem, así un test puede
    /// armar dos artículos con la misma principal: un estado que la base y el dominio impiden, para verificar que
    /// la importación no falle si igual lo encuentra.
    /// </summary>
    private static Articulo ConPrincipal(Articulo articulo, int idCatalogo)
    {
        var fuente = new CatalogoProveedor
        {
            Id = idCatalogo,
            IdProveedor = 1,
            CodigoProveedor = $"COD-{idCatalogo}",
            DescripcionProveedor = "Ítem del proveedor",
            CostoReposicion = articulo.CostoReposicion
        };
        fuente.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);
        return articulo;
    }

    /// <summary>
    /// Reemplaza la respuesta fija de <c>FindAsync</c> por la evaluación en memoria del predicado recibido.
    /// </summary>
    private void EvaluarPredicadosSobre(params Articulo[] articulos)
    {
        _articuloRepoMock.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(llamada => articulos
                .Where(llamada.Arg<Expression<Func<Articulo, bool>>>().Compile())
                .ToList());
    }

    [Fact]
    public async Task CrearProveedorAsync_CuitConGuionesYaRegistradoSinGuiones_LoDetectaComoDuplicado()
    {
        // Arrange: regresión de P-1. El proveedor existente se guardó como "20123456786" y el nuevo se escribe con
        // guiones; antes la búsqueda probaba "20123456786" y "20-12345678-6" contra un valor guardado crudo y,
        // según cómo se hubiera escrito el primero, no lo encontraba.
        var dto = new CrearProveedorDto { RazonSocial = "Distribuidora Sur", Cuit = "20-12345678-6" };
        var yaRegistrado = Proveedor.Crear("Distribuidora Sur", "20123456786");

        Expression<Func<Proveedor, bool>>? filtro = null;
        _proveedorRepoMock.FindAsync(Arg.Do<Expression<Func<Proveedor, bool>>>(f => filtro = f), false, Arg.Any<CancellationToken>())
            .Returns(callInfo => filtro!.Compile()(yaRegistrado) ? new List<Proveedor> { yaRegistrado } : new List<Proveedor>());

        // Act
        var act = async () => await _service.CrearProveedorAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*20123456786*");
        await _proveedorRepoMock.DidNotReceive().AddAsync(Arg.Any<Proveedor>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("30-11223344-5")]
    [InlineData("11111111111")]
    public async Task CrearProveedorAsync_CuitConDigitoVerificadorIncorrecto_LanzaValidationException(string cuit)
    {
        // Act
        var act = async () => await _service.CrearProveedorAsync(new CrearProveedorDto { RazonSocial = "Papelera Central", Cuit = cuit });

        // Assert
        await act.Should().ThrowAsync<FluentValidation.ValidationException>().WithMessage("*CUIT*");
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_ConPreferenciaDeClasificar_LaGuardaEnElProveedor()
    {
        // Arrange (Track 6.6, M-75): la importación guarda la preferencia; clasificar lo decide la interfaz (M-76).
        PrepararImportacion(new List<ItemCatalogoImportadoDto> { Fila("NUEVO") });
        var proveedor = ProveedoresDePrueba.ConId(1, Proveedor.Crear("Distribuidora Mayorista", "30712345671"));
        _proveedorRepoMock.GetByIdAsync(1, false, Arg.Any<CancellationToken>()).Returns(proveedor);

        // Act
        await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo() with { ClasificarCatalogo = true });

        // Assert
        proveedor.ClasificaCatalogo.Should().BeTrue();
        await _proveedorRepoMock.Received(1).UpdateAsync(proveedor, Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ImportarPlanillaProveedorAsync_SinPreferenciaDeClasificar_LaDesactivaEnElProveedor()
    {
        PrepararImportacion(new List<ItemCatalogoImportadoDto> { Fila("NUEVO") });
        var proveedor = ProveedoresDePrueba.ConId(1, Proveedor.Crear("Distribuidora Mayorista", "30712345671"));
        proveedor.ConfigurarClasificacionDelCatalogo(true);
        _proveedorRepoMock.GetByIdAsync(1, false, Arg.Any<CancellationToken>()).Returns(proveedor);

        await _service.ImportarPlanillaProveedorAsync(new MemoryStream(), Mapeo());

        proveedor.ClasificaCatalogo.Should().BeFalse();
    }

    [Fact]
    public async Task ListarItemsCatalogoAsync_IdDeCategoriaInvalido_LanzaValidationExceptionSinConsultar()
    {
        // Act
        var act = async () => await _service.ListarItemsCatalogoAsync(
            new ConsultaCatalogoProveedorDto { IdsCategoria = [0] });

        // Assert
        await act.Should().ThrowAsync<FluentValidation.ValidationException>();
        await _catalogoQueryMock.DidNotReceive().ObtenerCatalogoPaginadoAsync(
            Arg.Any<ConsultaCatalogoProveedorDto>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearProveedorAsync_ConflictoDeUnicidadConOtraTerminal_LanzaMensajeDeDuplicado()
    {
        // Arrange
        var dto = new CrearProveedorDto { RazonSocial = "Papelera Nueva", Cuit = "30-11223344-6" };
        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>());
        _unitOfWorkMock.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice único")));

        // Act
        var act = async () => await _service.CrearProveedorAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("*registrado con el CUIT 30112233446*");
    }

    [Fact]
    public async Task ActualizarProveedorAsync_ConflictoDeUnicidadConOtraTerminal_LanzaMensajeDeDuplicado()
    {
        // Arrange
        var existente = ProveedoresDePrueba.ConId(5, Proveedor.Crear("Nombre Anterior", "30-99999999-5"));
        _proveedorRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>()).Returns(existente);
        _proveedorRepoMock.FindAsync(Arg.Any<Expression<Func<Proveedor, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Proveedor>());
        _unitOfWorkMock.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice único")));
        var dto = new ActualizarProveedorDto { IdProveedor = 5, RazonSocial = "Nombre Nuevo", Cuit = "30-88888888-4" };

        // Act
        var act = async () => await _service.ActualizarProveedorAsync(dto);

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("*otro proveedor activo registrado con el CUIT 30888888884*");
    }

    private static CrearItemCatalogoDto ItemManualValido()
    {
        return new CrearItemCatalogoDto
        {
            IdProveedor = 5,
            CodigoProveedor = "  COD-001 ",
            Descripcion = "Cuaderno Rivadavia",
            CostoReposicion = 2500m,
            CodigoBarras = "7791234567890"
        };
    }

    private void DarProveedorExistente()
    {
        var proveedor = ProveedoresDePrueba.ConId(5, Proveedor.Crear("Papelera Central", "30-11223344-6"));
        _proveedorRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>()).Returns(proveedor);
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConDatosValidos_GuardaItemManualYDevuelveDto()
    {
        // Arrange
        DarProveedorExistente();
        _catalogoQueryMock.ObtenerMapaPorCodigosProveedorAsync(5, Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CatalogoProveedor>());

        // Act
        var resultado = await _service.CrearItemCatalogoAsync(ItemManualValido());

        // Assert
        resultado.CodigoProveedor.Should().Be("COD-001");
        resultado.ProveedorRazonSocial.Should().Be("Papelera Central");
        resultado.EsCargaManual.Should().BeTrue();
        resultado.EstaVinculado.Should().BeFalse();

        await _catalogoQueryMock.Received(1).AgregarAsync(
            Arg.Is<CatalogoProveedor>(c => c.IdProveedor == 5 && c.CodigoProveedor == "COD-001" && c.EsCargaManual),
            Arg.Any<CancellationToken>());
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private void ConDiccionarios(
        IReadOnlyList<TerminoDiccionarioDto>? terminos = null,
        IReadOnlyList<MarcaDiccionarioDto>? marcas = null,
        IReadOnlyList<CategoriaDto>? categorias = null)
    {
        _diccionariosMock.ObtenerParaLoteAsync(
                Arg.Any<int>(),
                Arg.Any<IReadOnlyCollection<string>>(),
                Arg.Any<IReadOnlyCollection<string>>(),
                Arg.Any<CancellationToken>())
            .Returns(new DiccionariosClasificacionDto
            {
                Terminos = terminos ?? [],
                Pares = [],
                Marcas = marcas ?? [],
                Prefijos = [],
                Equivalencias = [],
                Categorias = categorias ?? []
            });
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConReglasQueLoReconocen_LoGuardaYaClasificado()
    {
        // Arrange
        DarProveedorExistente();
        _catalogoQueryMock.ObtenerMapaPorCodigosProveedorAsync(5, Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CatalogoProveedor>());
        ConDiccionarios(
            terminos: [new TerminoDiccionarioDto { Termino = "CUADERNO", IdCategoria = 10 }],
            marcas: [new MarcaDiccionarioDto { IdMarca = 20, NombreMarca = "Rivadavia", Alias = [] }],
            categorias: [new CategoriaDto { IdCategoria = 10, NombreCategoria = "Cuadernos", IdRubro = 1, NombreRubro = "Papelería" }]);
        CatalogoProveedor? guardado = null;
        await _catalogoQueryMock.AgregarAsync(Arg.Do<CatalogoProveedor>(c => guardado = c), Arg.Any<CancellationToken>());

        // Act
        await _service.CrearItemCatalogoAsync(ItemManualValido() with { MarcaProveedor = "rivadavia" });

        // Assert: se clasifica antes de guardar, en la misma unidad de trabajo que el alta.
        guardado.Should().NotBeNull();
        guardado!.IdCategoriaSugerida.Should().Be(10);
        guardado.IdMarcaSugerida.Should().Be(20);
        guardado.ClasificacionPendiente.Should().BeFalse();
        guardado.RubroProveedor.Should().BeNull();
        guardado.CategoriaProveedor.Should().BeNull();
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConCodigoYaExistente_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        DarProveedorExistente();
        _catalogoQueryMock.ObtenerMapaPorCodigosProveedorAsync(5, Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CatalogoProveedor>
            {
                ["COD-001"] = CatalogoProveedor.Crear(5, "COD-001", "Ya cargado", 10m, null, null, null, null, false)
            });

        // Act
        var act = async () => await _service.CrearItemCatalogoAsync(ItemManualValido());

        // Assert
        await act.Should().ThrowAsync<DomainException>()
            .WithMessage("Ya existe un ítem con el código 'COD-001' en el catálogo de Papelera Central.");
        await _catalogoQueryMock.DidNotReceive().AgregarAsync(Arg.Any<CatalogoProveedor>(), Arg.Any<CancellationToken>());
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConProveedorInexistente_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        _proveedorRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>()).Returns((Proveedor?)null);

        // Act
        var act = async () => await _service.CrearItemCatalogoAsync(ItemManualValido());

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*proveedor*");
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConProveedorDadoDeBaja_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        var proveedor = ProveedoresDePrueba.ConId(5, Proveedor.Crear("Papelera Central", "30-11223344-6"));
        proveedor.MarkAsDeleted();
        _proveedorRepoMock.GetByIdAsync(5, false, Arg.Any<CancellationToken>()).Returns(proveedor);

        // Act
        var act = async () => await _service.CrearItemCatalogoAsync(ItemManualValido());

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*dado de baja*");
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConDatosInvalidos_LanzaValidationExceptionSinGuardar()
    {
        // Act
        var act = async () => await _service.CrearItemCatalogoAsync(ItemManualValido() with { CostoReposicion = 0m });

        // Assert
        await act.Should().ThrowAsync<ValidationException>();
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearItemCatalogoAsync_ConConflictoDeUnicidadConOtraTerminal_LanzaMensajeDeDuplicado()
    {
        // Arrange
        DarProveedorExistente();
        _catalogoQueryMock.ObtenerMapaPorCodigosProveedorAsync(5, Arg.Any<IEnumerable<string>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, CatalogoProveedor>());
        _unitOfWorkMock.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice único")));

        // Act
        var act = async () => await _service.CrearItemCatalogoAsync(ItemManualValido());

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*Ya existe un ítem con el código 'COD-001'*");
    }

    [Fact]
    public async Task ListarValoresDeClasificacionAsync_DelegaEnLaConsultaDelCatalogo()
    {
        // Arrange
        IReadOnlyList<ValorDelProveedorDto> valores =
        [
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Categoria, Rubro = "Papelería", Texto = "Resmas", CantidadDeItems = 3 }
        ];
        _catalogoQueryMock.ObtenerValoresDeClasificacionAsync(5, Arg.Any<CancellationToken>()).Returns(valores);

        // Act
        var resultado = await _service.ListarValoresDeClasificacionAsync(5);

        // Assert
        resultado.Should().BeSameAs(valores);
    }

    [Fact]
    public async Task EliminarItemCatalogoAsync_ConItemInexistente_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        _catalogoQueryMock.ObtenerPorIdAsync(99, Arg.Any<CancellationToken>()).Returns((CatalogoProveedor?)null);

        // Act
        var act = async () => await _service.EliminarItemCatalogoAsync(99);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*No se encontró el ítem de catálogo con ID 99*");
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EliminarItemCatalogoAsync_ConItemVinculado_LanzaDomainExceptionSinGuardar()
    {
        // Arrange
        var item = CatalogoProveedor.Crear(5, "COD-001", "Resma", 100m, null, null, null, null, true);
        item.AsignarArticulo(new Articulo { Descripcion = "Resma A4" });
        _catalogoQueryMock.ObtenerPorIdAsync(7, Arg.Any<CancellationToken>()).Returns(item);

        // Act
        var act = async () => await _service.EliminarItemCatalogoAsync(7);

        // Assert
        await act.Should().ThrowAsync<DomainException>().WithMessage("*fuente de un artículo*");
        item.IsDeleted.Should().BeFalse();
        await _unitOfWorkMock.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EliminarItemCatalogoAsync_ConItemLibre_LoDaDeBajaYGuarda()
    {
        // Arrange
        var item = CatalogoProveedor.Crear(5, "COD-001", "Resma", 100m, null, null, null, null, true);
        _catalogoQueryMock.ObtenerPorIdAsync(7, Arg.Any<CancellationToken>()).Returns(item);

        // Act
        await _service.EliminarItemCatalogoAsync(7);

        // Assert
        item.IsDeleted.Should().BeTrue();
        await _unitOfWorkMock.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
