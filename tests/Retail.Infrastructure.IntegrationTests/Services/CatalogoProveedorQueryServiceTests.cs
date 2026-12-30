using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Proveedores;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

public class CatalogoProveedorQueryServiceTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_CatQ_{Guid.NewGuid():N}";
    private DbContextOptions<RetailDbContext> _options = null!;
    private RetailDbContext _context = null!;
    private CatalogoProveedorQueryService _sut = null!;

    public async Task InitializeAsync()
    {
        var connectionString = ServidorDePruebas.CadenaDeConexion(_dbName);
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(connectionString)
            .Options;
        _options = options;

        _context = new RetailDbContext(options);
        await _context.Database.CrearDesdePlantillaAsync();

        _sut = new CatalogoProveedorQueryService(_context);
    }

    public async Task DisposeAsync()
    {
        await _context.Database.EnsureDeletedAsync();
        await _context.DisposeAsync();
    }

    public void Dispose()
    {
        _context?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// SQL Server admite como máximo 2.100 parámetros por consulta. Este test verifica que buscar más códigos
    /// que ese límite funciona: EF Core 8 envía la lista como un único parámetro JSON (OPENJSON).
    /// Protege ante un cambio de versión de EF Core que modifique esa traducción (handoff, sección 6.2).
    /// </summary>
    [Fact]
    public async Task ObtenerMapaPorCodigosProveedorAsync_ConMasDe2100Codigos_RetornaCoincidenciasSinExcepcion()
    {
        // Arrange: 2.500 ítems persistidos para un proveedor
        const int existentes = 2500;
        var proveedor = Proveedor.Crear("Distribuidora Sur", "30-12345678-1");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        _context.CatalogosProveedores.AddRange(Enumerable.Range(1, existentes).Select(i => new CatalogoProveedor
        {
            IdProveedor = proveedor.Id,
            CodigoProveedor = $"COD-{i:D5}",
            DescripcionProveedor = $"Producto {i}",
            CostoReposicion = 100m
        }));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // 3.000 códigos buscados: los 2.500 existentes más 500 que no existen
        var codigosBuscados = Enumerable.Range(1, 3000).Select(i => $"COD-{i:D5}").ToList();

        // Act
        var mapa = await _sut.ObtenerMapaPorCodigosProveedorAsync(proveedor.Id, codigosBuscados);

        // Assert
        mapa.Should().HaveCount(existentes);
        mapa.Should().ContainKey("COD-00001").And.ContainKey($"COD-{existentes:D5}");
        mapa.Should().NotContainKey("COD-02501");
    }

    private async Task<Proveedor> CrearProveedorAsync()
    {
        var proveedor = Proveedor.Crear("Distribuidora Centro", "30-12345678-1");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor;
    }

    private static CatalogoProveedor CrearItem(int idProveedor, string codigo, string descripcion, string? codigoBarras = null)
    {
        return new CatalogoProveedor
        {
            IdProveedor = idProveedor,
            CodigoProveedor = codigo,
            DescripcionProveedor = descripcion,
            CodigoBarras = codigoBarras,
            CostoReposicion = 100m
        };
    }

    /// <summary>
    /// Artículo de la tienda; con <paramref name="fuente"/>, la tiene como fuente y principal (A-16). La fuente debe
    /// estar guardada en el mismo contexto.
    /// </summary>
    private static Articulo CrearArticulo(string descripcion, string? codigoBarras = null, CatalogoProveedor? fuente = null)
    {
        var articulo = new Articulo
        {
            Descripcion = descripcion,
            CodigoBarras = codigoBarras,
            CostoReposicion = 100m,
            PorcentajeGanancia = 50,
            PrecioVenta = 150m,
            StockActual = 7,
            StockMinimo = 1
        };

        if (fuente != null)
        {
            fuente.AsignarArticulo(articulo);
            articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);
        }

        return articulo;
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConItemVinculado_ExponeDatosDelArticulo()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        var vinculado = CrearItem(proveedor.Id, "V1", "Item vinculado");
        var libre = CrearItem(proveedor.Id, "L1", "Item libre");
        _context.CatalogosProveedores.AddRange(vinculado, libre);
        await _context.SaveChangesAsync();
        var articulo = CrearArticulo("Mi articulo", fuente: vinculado);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id });

        // Assert
        var v = res.Items.Single(i => i.CodigoProveedor == "V1");
        v.EstaVinculado.Should().BeTrue();
        v.IdArticuloVinculado.Should().Be(articulo.Id);
        v.NombreArticuloTienda.Should().Be("Mi articulo");
        v.PrecioVentaTienda.Should().Be(150m);
        v.StockActualTienda.Should().Be(7);
        v.CoincideConArticuloTienda.Should().BeFalse();
        v.ProveedorRazonSocial.Should().Be("Distribuidora Centro");

        var l = res.Items.Single(i => i.CodigoProveedor == "L1");
        l.EstaVinculado.Should().BeFalse();
        l.IdArticuloVinculado.Should().BeNull();
        l.NombreArticuloTienda.Should().BeNull();
        l.PrecioVentaTienda.Should().BeNull();
        l.StockActualTienda.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConFiltrosDeVinculacion_SeparaIncorporadosDeLosPendientes()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        var vinculado = CrearItem(proveedor.Id, "V1", "Item vinculado");
        var libre = CrearItem(proveedor.Id, "L1", "Item libre");
        _context.CatalogosProveedores.AddRange(vinculado, libre);
        await _context.SaveChangesAsync();
        _context.Articulos.Add(CrearArticulo("Mi articulo", fuente: vinculado));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var sinIncorporar = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { EstadoVinculacion = EstadoVinculacionCatalogoEnum.SinIncorporar });
        var yaEnTienda = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { EstadoVinculacion = EstadoVinculacionCatalogoEnum.YaEnTienda });

        // Assert
        sinIncorporar.Items.Should().ContainSingle(i => i.CodigoProveedor == "L1");
        sinIncorporar.TotalRegistros.Should().Be(1);
        yaEnTienda.Items.Should().ContainSingle(i => i.CodigoProveedor == "V1");
        yaEnTienda.TotalRegistros.Should().Be(1);
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConArticuloDadoDeBaja_NoLoCuentaComoVinculado()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        var item = CrearItem(proveedor.Id, "V1", "Item");
        _context.CatalogosProveedores.Add(item);
        await _context.SaveChangesAsync();
        var articulo = CrearArticulo("Dado de baja", fuente: item);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        articulo.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { EstadoVinculacion = EstadoVinculacionCatalogoEnum.SinIncorporar });

        // Assert
        var dto = res.Items.Should().ContainSingle().Subject;
        dto.EstaVinculado.Should().BeFalse();
        dto.IdArticuloVinculado.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConFuenteAdicional_LaMuestraVinculadaAlArticulo()
    {
        // Arrange: el artículo tiene una fuente principal y una adicional (Track 4.3, J6)
        var proveedor = await CrearProveedorAsync();
        var principal = CrearItem(proveedor.Id, "P1", "Item principal");
        var adicional = CrearItem(proveedor.Id, "A1", "Item adicional");
        _context.CatalogosProveedores.AddRange(principal, adicional);
        await _context.SaveChangesAsync();
        var articulo = CrearArticulo("Mi articulo", fuente: principal);
        adicional.AsignarArticulo(articulo);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var yaEnTienda = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            EstadoVinculacion = EstadoVinculacionCatalogoEnum.YaEnTienda
        });

        // Assert
        yaEnTienda.Items.Should().HaveCount(2)
            .And.OnlyContain(i => i.EstaVinculado && i.IdArticuloVinculado == articulo.Id);
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConCodigoDeBarrasDeArticuloPropioNoVinculado_MarcaLaCoincidencia()
    {
        // Arrange: la comparación no distingue mayúsculas (intercalación por defecto de la columna)
        var proveedor = await CrearProveedorAsync();
        _context.CatalogosProveedores.AddRange(
            CrearItem(proveedor.Id, "C1", "Coincide", "ABC123"),
            CrearItem(proveedor.Id, "C2", "No coincide", "ZZZ999"),
            CrearItem(proveedor.Id, "C3", "Sin codigo"));
        await _context.SaveChangesAsync();
        _context.Articulos.Add(CrearArticulo("Propio", "abc123"));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id });

        // Assert
        res.Items.Single(i => i.CodigoProveedor == "C1").CoincideConArticuloTienda.Should().BeTrue();
        res.Items.Single(i => i.CodigoProveedor == "C2").CoincideConArticuloTienda.Should().BeFalse();
        res.Items.Single(i => i.CodigoProveedor == "C3").CoincideConArticuloTienda.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConCodigoAdicionalDeUnArticulo_MarcaLaCoincidencia()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        _context.CatalogosProveedores.AddRange(
            CrearItem(proveedor.Id, "C1", "Coincide", "777"),
            CrearItem(proveedor.Id, "C2", "Código liberado", "888"));
        var articulo = CrearArticulo("Propio", "555");
        articulo.ReemplazarCodigosAdicionales(["777", "888"]);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        articulo.ReemplazarCodigosAdicionales(["777"]);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id });

        // Assert
        res.Items.Single(i => i.CodigoProveedor == "C1").CoincideConArticuloTienda.Should().BeTrue();
        res.Items.Single(i => i.CodigoProveedor == "C2").CoincideConArticuloTienda.Should().BeFalse();
    }

    /// <summary>
    /// El costo de una página depende de sus filas, no del tamaño de la tienda (Ley 8). Se miden las lecturas lógicas,
    /// que no varían con la velocidad de la máquina: con la coincidencia por código de barras resuelta en un solo EXISTS
    /// con OR eran cientos de miles, porque recorría todos los artículos por cada fila.
    /// </summary>
    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_Con17MilItemsY5MilArticulos_NoRecorreLaTiendaPorCadaFila()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        await _context.Database.ExecuteSqlAsync($"""
            WITH numeros AS (SELECT TOP (17000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_columns a CROSS JOIN sys.all_columns b)
            INSERT INTO CATALOGOS_PROVEEDORES (id_proveedor, codigo_proveedor, codigo_barras, descripcion_proveedor, precio_costo, fecha_actualizacion, created_at)
            SELECT {proveedor.Id}, CONCAT('COD-', n), CONCAT('779', n), CONCAT('Producto ', n), 100, SYSUTCDATETIME(), SYSUTCDATETIME() FROM numeros;

            WITH numeros AS (SELECT TOP (5000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n FROM sys.all_columns a CROSS JOIN sys.all_columns b)
            INSERT INTO ARTICULOS (descripcion, codigo_barras, costo_reposicion, porcentaje_ganancia, precio_venta, stock_actual, stock_minimo, es_servicio, created_at)
            SELECT CONCAT('Artículo ', n), CONCAT('9', n), 100, 50, 150, 5, 1, 0, SYSUTCDATETIME() FROM numeros;

            INSERT INTO ARTICULOS_CODIGOS_BARRAS (id_articulo, codigo, created_at)
            SELECT TOP (500) id_articulo, CONCAT('8', id_articulo), SYSUTCDATETIME() FROM ARTICULOS ORDER BY id_articulo;

            UPDATE STATISTICS CATALOGOS_PROVEEDORES;
            UPDATE STATISTICS ARTICULOS;
            UPDATE STATISTICS ARTICULOS_CODIGOS_BARRAS;
            """);
        await _context.Database.OpenConnectionAsync();
        var consulta = new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id, Pagina = 1, TamañoPagina = 50 };

        // La primera ejecución también lee para compilar los planes: se mide la segunda.
        await _sut.ObtenerCatalogoPaginadoAsync(consulta);
        var antes = await EstadisticasSqlServer.LecturasLogicasDeLaSesionAsync(_context);

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(consulta);

        // Assert
        var lecturas = await EstadisticasSqlServer.LecturasLogicasDeLaSesionAsync(_context) - antes;
        res.TotalRegistros.Should().Be(17000);
        res.Items.Should().HaveCount(50);
        lecturas.Should().BeInRange(1, 20_000);
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConArticuloConOtraFuenteYElMismoCodigoDeBarras_MarcaLaCoincidencia()
    {
        // Arrange: el artículo ya tiene otra fuente, y el ítem se le puede sumar como adicional (Track 4.3, K4)
        var proveedor = await CrearProveedorAsync();
        var otro = CrearItem(proveedor.Id, "O1", "Otro");
        var candidato = CrearItem(proveedor.Id, "C1", "Candidato", "555");
        _context.CatalogosProveedores.AddRange(otro, candidato);
        await _context.SaveChangesAsync();
        _context.Articulos.Add(CrearArticulo("Vinculado a otro", "555", otro));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id });

        // Assert
        res.Items.Single(i => i.CodigoProveedor == "C1").CoincideConArticuloTienda.Should().BeTrue();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConPresentacionDerivadaConElMismoCodigoDeBarras_NoMarcaCoincidencia()
    {
        // Arrange: una presentación derivada no puede tener fuentes (RF-21), así que no es candidata
        var proveedor = await CrearProveedorAsync();
        _context.CatalogosProveedores.Add(CrearItem(proveedor.Id, "C1", "Candidato", "555"));
        var origen = CrearArticulo("Pack");
        _context.Articulos.Add(origen);
        await _context.SaveChangesAsync();
        var derivado = CrearArticulo("Unidad", "555");
        derivado.DefinirComoPresentacionDe(origen, 10, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(derivado);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var res = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id });

        // Assert
        res.Items.Single().CoincideConArticuloTienda.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConDescripcionesIguales_DesempataPorIdYPaginaSinRepetir()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        var i1 = CrearItem(proveedor.Id, "A1", "Igual");
        var i2 = CrearItem(proveedor.Id, "A2", "Igual");
        var i3 = CrearItem(proveedor.Id, "A3", "Igual");
        _context.CatalogosProveedores.AddRange(i1, i2, i3);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var pag1 = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { Pagina = 1, TamañoPagina = 2 });
        var pag2 = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { Pagina = 2, TamañoPagina = 2 });

        // Assert
        pag1.Items.Select(i => i.Id).Should().Equal(i1.Id, i2.Id);
        pag2.Items.Select(i => i.Id).Should().Equal(i3.Id);
        pag1.TotalRegistros.Should().Be(3);
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_TerminoSinAcentos_EncuentraLaDescripcionAcentuadaYRespetaLaEnie()
    {
        // Arrange: descripcion_proveedor usa Modern_Spanish_CI_AI
        var proveedor = Proveedor.Crear("Distribuidora Norte", "30-87654321-0");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();

        _context.CatalogosProveedores.AddRange(
            new CatalogoProveedor { IdProveedor = proveedor.Id, CodigoProveedor = "A1", DescripcionProveedor = "Compás escolar metálico", CostoReposicion = 100m },
            new CatalogoProveedor { IdProveedor = proveedor.Id, CodigoProveedor = "A2", DescripcionProveedor = "Agenda año 2027", CostoReposicion = 100m });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var sinAcentos = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id, TerminoBusqueda = "COMPAS ESCOLAR" });
        var conEnie = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id, TerminoBusqueda = "año" });
        var sinEnie = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id, TerminoBusqueda = "ano" });

        // Assert
        sinAcentos.Items.Should().ContainSingle(i => i.CodigoProveedor == "A1");
        conEnie.Items.Should().ContainSingle(i => i.CodigoProveedor == "A2");
        sinEnie.Items.Should().BeEmpty("en castellano la ñ es una letra distinta de la n");
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConBusqueda_FechaUltimaPlanillaEsLaMasRecienteDelCatalogoVigenteDelProveedor()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        var otroProveedor = Proveedor.Crear("Distribuidora Norte", "30-87654321-0");
        _context.Proveedores.Add(otroProveedor);
        await _context.SaveChangesAsync();

        var antiguo = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        antiguo.FechaActualizacion = new DateTime(2026, 10, 1, 12, 0, 0);
        var reciente = CrearItem(proveedor.Id, "A-2", "Lápiz negro");
        reciente.FechaActualizacion = new DateTime(2026, 10, 15, 12, 0, 0);
        var dadoDeBaja = CrearItem(proveedor.Id, "A-3", "Goma blanca");
        dadoDeBaja.FechaActualizacion = new DateTime(2026, 10, 20, 12, 0, 0);
        var deOtroProveedor = CrearItem(otroProveedor.Id, "B-1", "Regla");
        deOtroProveedor.FechaActualizacion = new DateTime(2026, 10, 25, 12, 0, 0);
        _context.CatalogosProveedores.AddRange(antiguo, reciente, dadoDeBaja, deOtroProveedor);
        await _context.SaveChangesAsync();
        dadoDeBaja.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act: la búsqueda solo trae el ítem antiguo, pero la fecha es la de la lista completa.
        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            TerminoBusqueda = "Cuaderno",
            Pagina = 1,
            TamañoPagina = 50
        });

        // Assert: ni el ítem dado de baja ni el de otro proveedor cuentan.
        resultado.Items.Should().ContainSingle();
        resultado.FechaUltimaPlanilla.Should().Be(new DateTime(2026, 10, 15, 12, 0, 0));
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ProveedorSinCatalogo_FechaUltimaPlanillaNula()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();

        // Act
        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            Pagina = 1,
            TamañoPagina = 50
        });

        // Assert
        resultado.FechaUltimaPlanilla.Should().BeNull();
    }

    // ---------- Clasificación sugerida del catálogo (Track 6.6, Fase 8) ----------

    private sealed record Taxonomia(Categoria Cuadernos, Categoria DeBaja, Marca Rivadavia);

    private async Task<Taxonomia> SembrarTaxonomiaAsync()
    {
        var rubro = Rubro.Crear("Librería");
        _context.Rubros.Add(rubro);
        await _context.SaveChangesAsync();

        var cuadernos = Categoria.Crear("Cuadernos", rubro.Id);
        var deBaja = Categoria.Crear("Categoría de baja", rubro.Id);
        var rivadavia = Marca.Crear("Rivadavia");
        _context.Categorias.AddRange(cuadernos, deBaja);
        _context.Marcas.Add(rivadavia);
        await _context.SaveChangesAsync();

        deBaja.MarkAsDeleted();
        await _context.SaveChangesAsync();
        return new Taxonomia(cuadernos, deBaja, rivadavia);
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_FiltroPorCategoria_DevuelveSoloLosSugeridosConEsaCategoria()
    {
        var proveedor = await CrearProveedorAsync();
        var taxonomia = await SembrarTaxonomiaAsync();
        var conCategoria = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        conCategoria.RegistrarClasificacionSugerida(taxonomia.Cuadernos.Id, taxonomia.Rivadavia.Id);
        var sinCategoria = CrearItem(proveedor.Id, "A-2", "Cosa rara");
        sinCategoria.RegistrarClasificacionSugerida(null, null);
        _context.CatalogosProveedores.AddRange(conCategoria, sinCategoria);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            IdsCategoria = [taxonomia.Cuadernos.Id]
        });

        var item = resultado.Items.Should().ContainSingle().Subject;
        item.CodigoProveedor.Should().Be("A-1");
        item.CategoriaSugerida.Should().Be("Cuadernos");
        item.MarcaSugerida.Should().Be("Rivadavia");
        item.FechaClasificacion.Should().NotBeNull();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_FiltroPorMarca_DevuelveSoloLosSugeridosConEsaMarca()
    {
        var proveedor = await CrearProveedorAsync();
        var taxonomia = await SembrarTaxonomiaAsync();
        var conMarca = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        conMarca.RegistrarClasificacionSugerida(null, taxonomia.Rivadavia.Id);
        var sinMarca = CrearItem(proveedor.Id, "A-2", "Lápiz");
        sinMarca.RegistrarClasificacionSugerida(taxonomia.Cuadernos.Id, null);
        _context.CatalogosProveedores.AddRange(conMarca, sinMarca);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            IdsMarca = [taxonomia.Rivadavia.Id]
        });

        resultado.Items.Should().ContainSingle().Which.CodigoProveedor.Should().Be("A-1");
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_FiltroSinCategoria_IncluyeCategoriaDadaDeBajaYExcluyePendientes()
    {
        var proveedor = await CrearProveedorAsync();
        var taxonomia = await SembrarTaxonomiaAsync();
        var clasificado = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        clasificado.RegistrarClasificacionSugerida(taxonomia.Cuadernos.Id, null);
        var sinRegla = CrearItem(proveedor.Id, "A-2", "Cosa rara");
        sinRegla.RegistrarClasificacionSugerida(null, null);
        var categoriaDeBaja = CrearItem(proveedor.Id, "A-3", "Item de categoría borrada");
        categoriaDeBaja.RegistrarClasificacionSugerida(taxonomia.DeBaja.Id, null);
        var pendiente = CrearItem(proveedor.Id, "A-4", "Todavía sin procesar");
        _context.CatalogosProveedores.AddRange(clasificado, sinRegla, categoriaDeBaja, pendiente);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            IdsCategoria = [ConsultaCatalogoProveedorDto.IdSinCategoria]
        });

        resultado.Items.Select(i => i.CodigoProveedor).Should().BeEquivalentTo("A-2", "A-3");
        resultado.Items.Single(i => i.CodigoProveedor == "A-3").CategoriaSugerida.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_VariasCategorias_DevuelveLaUnion()
    {
        var proveedor = await CrearProveedorAsync();
        var taxonomia = await SembrarTaxonomiaAsync();
        var otra = Categoria.Crear("Lápices", _context.Rubros.First().Id);
        _context.Categorias.Add(otra);
        await _context.SaveChangesAsync();
        var uno = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        uno.RegistrarClasificacionSugerida(taxonomia.Cuadernos.Id, null);
        var dos = CrearItem(proveedor.Id, "A-2", "Lápiz negro");
        dos.RegistrarClasificacionSugerida(otra.Id, null);
        var tres = CrearItem(proveedor.Id, "A-3", "Cosa rara");
        tres.RegistrarClasificacionSugerida(null, null);
        _context.CatalogosProveedores.AddRange(uno, dos, tres);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            IdsCategoria = [taxonomia.Cuadernos.Id, otra.Id]
        });

        resultado.Items.Select(i => i.CodigoProveedor).Should().BeEquivalentTo("A-1", "A-2");
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_CategoriaMasSinCategoria_DevuelveLaUnionYExcluyePendientes()
    {
        var proveedor = await CrearProveedorAsync();
        var taxonomia = await SembrarTaxonomiaAsync();
        var conCategoria = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        conCategoria.RegistrarClasificacionSugerida(taxonomia.Cuadernos.Id, null);
        var sinRegla = CrearItem(proveedor.Id, "A-2", "Cosa rara");
        sinRegla.RegistrarClasificacionSugerida(null, null);
        var pendiente = CrearItem(proveedor.Id, "A-3", "Todavía sin procesar");
        _context.CatalogosProveedores.AddRange(conCategoria, sinRegla, pendiente);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto
        {
            IdProveedor = proveedor.Id,
            IdsCategoria = [taxonomia.Cuadernos.Id, ConsultaCatalogoProveedorDto.IdSinCategoria]
        });

        resultado.Items.Select(i => i.CodigoProveedor).Should().BeEquivalentTo("A-1", "A-2");
    }

    [Fact]
    public async Task ObtenerParaClasificarAsync_SoloPendientes_DevuelveLosSinFechaDelProveedorVigentes()
    {
        var proveedor = await CrearProveedorAsync();
        var clasificado = CrearItem(proveedor.Id, "A-1", "Cuaderno");
        clasificado.RegistrarClasificacionSugerida(null, null);
        var pendiente = CrearItem(proveedor.Id, "A-2", "Lápiz");
        var pendienteDeBaja = CrearItem(proveedor.Id, "A-3", "Goma");
        _context.CatalogosProveedores.AddRange(clasificado, pendiente, pendienteDeBaja);
        await _context.SaveChangesAsync();
        pendienteDeBaja.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var soloPendientes = await _sut.ObtenerParaClasificarAsync(proveedor.Id, soloPendientes: true);
        var todos = await _sut.ObtenerParaClasificarAsync(proveedor.Id, soloPendientes: false);

        soloPendientes.Select(c => c.CodigoProveedor).Should().BeEquivalentTo("A-2");
        todos.Select(c => c.CodigoProveedor).Should().BeEquivalentTo("A-1", "A-2");
    }

    [Fact]
    public async Task ObtenerValoresDeClasificacionAsync_AgrupaValoresDistintosConSuCantidad()
    {
        var proveedor = await CrearProveedorAsync();
        var otroProveedor = Proveedor.Crear("Distribuidora Norte", "30-87654321-0");
        _context.Proveedores.Add(otroProveedor);
        await _context.SaveChangesAsync();

        var a = CrearItem(proveedor.Id, "A-1", "Cuaderno rayado");
        a.ActualizarClasificacionDelProveedor("Papelería", "Cuadernos", "Rivadavia");
        var b = CrearItem(proveedor.Id, "A-2", "Cuaderno liso");
        b.ActualizarClasificacionDelProveedor("Papelería", "Cuadernos", "Rivadavia");
        var c = CrearItem(proveedor.Id, "A-3", "Lápiz");
        c.ActualizarClasificacionDelProveedor("Papelería", null, null);
        var sinDatos = CrearItem(proveedor.Id, "A-4", "Goma");
        var ajeno = CrearItem(otroProveedor.Id, "B-1", "Regla");
        ajeno.ActualizarClasificacionDelProveedor("Otro", "Otra", "Otra marca");
        _context.CatalogosProveedores.AddRange(a, b, c, sinDatos, ajeno);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var valores = await _sut.ObtenerValoresDeClasificacionAsync(proveedor.Id);

        valores.Should().BeEquivalentTo(new[]
        {
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Categoria, Rubro = "Papelería", Texto = "Cuadernos", CantidadDeItems = 2 },
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Categoria, Rubro = "Papelería", Texto = null, CantidadDeItems = 1 },
            new ValorDelProveedorDto { Tipo = TipoEquivalenciaEnum.Marca, Texto = "Rivadavia", CantidadDeItems = 2 }
        });
    }

    /// <summary>
    /// M-84: con ítems en seguimiento, cada UPDATE lleva siempre las columnas que la planilla puede cambiar, haya
    /// cambiado el precio, la descripción o nada. Los cambios se reparten al azar, como en una planilla real: los lotes
    /// completos tienen que salir con el mismo texto y sin el proveedor, el código, el alta ni el artículo vinculado.
    /// </summary>
    [Fact]
    public async Task ActualizarAsync_ItemsEnSeguimientoConCambiosMezclados_EnviaLotesCompletosConElMismoTexto()
    {
        // Arrange
        int idProveedor = await CrearCatalogoAsync(100);
        var medidor = new MedidorDeComandosSql();
        await using var contexto = ContextoMedido(medidor);
        var servicio = new CatalogoProveedorQueryService(contexto);
        var items = await contexto.CatalogosProveedores.OrderBy(c => c.Id).ToListAsync();
        var aleatorio = new Random(7);
        foreach (var item in items)
        {
            decimal costo = aleatorio.NextDouble() < 0.3 ? 120m : item.CostoReposicion;
            string descripcion = aleatorio.NextDouble() < 0.1 ? $"{item.DescripcionProveedor} NUEVO" : item.DescripcionProveedor;
            item.ActualizarPrecio(costo, descripcion);
            await servicio.ActualizarAsync(item);
        }

        // Act
        await contexto.SaveChangesAsync();

        // Assert: 100 UPDATE = dos lotes completos de 42 y uno de 16
        medidor.TextosDeEscritura.Should().HaveCount(3);
        medidor.TextosDeEscritura[1].Should().Be(medidor.TextosDeEscritura[0]);
        medidor.TextosDeEscritura.Should().OnlyContain(t =>
            !t.Contains("[id_proveedor] =") && !t.Contains("[codigo_proveedor] =") &&
            !t.Contains("[id_articulo] =") && !t.Contains("[created_at] ="));

        await using var lectura = new RetailDbContext(_options);
        var guardados = await lectura.CatalogosProveedores.AsNoTracking().Where(c => c.IdProveedor == idProveedor).OrderBy(c => c.Id).ToListAsync();
        guardados.Select(c => (c.CostoReposicion, c.DescripcionProveedor))
            .Should().Equal(items.Select(c => (c.CostoReposicion, c.DescripcionProveedor)));
    }

    /// <summary>M-84 conserva el contrato para un ítem que el contexto no sigue: se actualiza entero.</summary>
    [Fact]
    public async Task ActualizarAsync_ItemDesconectado_LoActualizaConTodasLasColumnas()
    {
        // Arrange
        await CrearCatalogoAsync(1);
        var medidor = new MedidorDeComandosSql();
        await using var contexto = ContextoMedido(medidor);
        var item = await contexto.CatalogosProveedores.AsNoTracking().SingleAsync();
        item.CostoReposicion = 130m;

        // Act
        await new CatalogoProveedorQueryService(contexto).ActualizarAsync(item);
        await contexto.SaveChangesAsync();

        // Assert
        medidor.TextosDeEscritura.Should().ContainSingle().Which.Should().Contain("[id_proveedor] =");
        await using var lectura = new RetailDbContext(_options);
        (await lectura.CatalogosProveedores.AsNoTracking().SingleAsync()).CostoReposicion.Should().Be(130m);
    }

    /// <summary>
    /// M-84 suma columnas, no excluye: si cambia una columna que la planilla no toca, EF Core la detecta y se guarda.
    /// </summary>
    [Fact]
    public async Task ActualizarAsync_CambioEnColumnaQueLaPlanillaNoToca_TambienSeGuarda()
    {
        // Arrange
        await CrearCatalogoAsync(1);
        var medidor = new MedidorDeComandosSql();
        await using var contexto = ContextoMedido(medidor);
        var item = await contexto.CatalogosProveedores.SingleAsync();
        item.CodigoProveedor = "C-999";

        // Act
        await new CatalogoProveedorQueryService(contexto).ActualizarAsync(item);
        await contexto.SaveChangesAsync();

        // Assert
        medidor.TextosDeEscritura.Should().ContainSingle().Which.Should().Contain("[codigo_proveedor] =");
        await using var lectura = new RetailDbContext(_options);
        (await lectura.CatalogosProveedores.AsNoTracking().SingleAsync()).CodigoProveedor.Should().Be("C-999");
    }

    private RetailDbContext ContextoMedido(MedidorDeComandosSql medidor)
    {
        return new RetailDbContext(new DbContextOptionsBuilder<RetailDbContext>(_options).AddInterceptors(medidor).Options);
    }

    private async Task<int> CrearCatalogoAsync(int cantidad)
    {
        var proveedor = Proveedor.Crear("Distribuidora Sur", "30-12345678-1");
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        _context.CatalogosProveedores.AddRange(Enumerable.Range(1, cantidad).Select(i => new CatalogoProveedor
        {
            IdProveedor = proveedor.Id,
            CodigoProveedor = $"C-{i:D3}",
            DescripcionProveedor = $"Cuaderno {i}",
            CostoReposicion = 100m
        }));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
        return proveedor.Id;
    }

    [Fact]
    public async Task ObtenerCatalogoPaginadoAsync_ConItemManualMasRecienteQueLaPlanilla_FechaUltimaPlanillaIgnoraAlManual()
    {
        // Arrange: el ítem manual es más nuevo, pero no viene de ninguna planilla
        var proveedor = await CrearProveedorAsync();
        var dePlanilla = CrearItem(proveedor.Id, "P-1", "Cuaderno rayado");
        dePlanilla.FechaActualizacion = new DateTime(2026, 10, 1, 12, 0, 0);
        var manual = CatalogoProveedor.Crear(proveedor.Id, "M-1", "Lápiz cargado a mano", 50m, null, null, null, null, esCargaManual: true);
        manual.FechaActualizacion = new DateTime(2026, 11, 20, 12, 0, 0);
        _context.CatalogosProveedores.AddRange(dePlanilla, manual);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerCatalogoPaginadoAsync(new ConsultaCatalogoProveedorDto { IdProveedor = proveedor.Id });

        // Assert
        resultado.FechaUltimaPlanilla.Should().Be(new DateTime(2026, 10, 1, 12, 0, 0));
        resultado.Items.Single(i => i.CodigoProveedor == "M-1").EsCargaManual.Should().BeTrue();
        resultado.Items.Single(i => i.CodigoProveedor == "P-1").EsCargaManual.Should().BeFalse();
    }

    [Fact]
    public async Task ActualizarAsync_ItemManualAbsorbidoPorLaPlanilla_QuedaConEsCargaManualFalsoEnLaBase()
    {
        // Arrange
        var proveedor = await CrearProveedorAsync();
        var manual = CatalogoProveedor.Crear(proveedor.Id, "M-1", "Lápiz", 50m, null, null, null, null, esCargaManual: true);
        _context.CatalogosProveedores.Add(manual);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var seguido = await _context.CatalogosProveedores.SingleAsync(c => c.CodigoProveedor == "M-1");

        // Act
        seguido.ActualizarPrecio(60m);
        await _sut.ActualizarAsync(seguido);
        await _context.SaveChangesAsync();

        // Assert
        await using var lectura = new RetailDbContext(_options);
        var guardado = await lectura.CatalogosProveedores.AsNoTracking().SingleAsync(c => c.CodigoProveedor == "M-1");
        guardado.EsCargaManual.Should().BeFalse();
        guardado.CostoReposicion.Should().Be(60m);
    }
}
