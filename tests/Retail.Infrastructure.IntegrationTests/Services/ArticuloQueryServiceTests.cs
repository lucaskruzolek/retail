using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Articulos;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;
using Retail.Infrastructure.Persistence.Services;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests.Services;

public class ArticuloQueryServiceTests : IAsyncLifetime, IDisposable
{
    private readonly string _dbName = $"RetailDb_Test_ArtQ_{Guid.NewGuid():N}";
    private RetailDbContext _context = null!;
    private ArticuloQueryService _sut = null!;

    public async Task InitializeAsync()
    {
        var connectionString = ServidorDePruebas.CadenaDeConexion(_dbName);
        var options = new DbContextOptionsBuilder<RetailDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        _context = new RetailDbContext(options);
        await _context.Database.CrearDesdePlantillaAsync();

        _sut = new ArticuloQueryService(_context);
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

    // Toda categoría necesita un rubro existente (FK obligatoria, Track 6.5).
    private async Task<int> IdRubroAsync()
    {
        var rubro = Rubro.Crear("General");
        await _context.Rubros.AddAsync(rubro);
        await _context.SaveChangesAsync();
        return rubro.Id;
    }

    [Fact]
    public async Task CodigoAdicional_EncuentraElArticuloYSeLiberaAlDarloDeBaja()
    {
        var articulo = new Articulo { CodigoBarras = "111", Descripcion = "Lapicera", PrecioVenta = 100 };
        articulo.ReemplazarCodigosAdicionales(["222999"]);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();

        (await _sut.ObtenerParaVentaPorCodigoBarrasAsync("222999"))!.IdArticulo.Should().Be(articulo.Id);
        (await _sut.BuscarParaVentaAsync("2299", 10)).Should().ContainSingle();
        var pagina = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "222999" });
        pagina.Items.Should().ContainSingle().Which.CodigosAdicionales.Should().Equal("222999");

        articulo.MarkAsDeleted();
        await _context.SaveChangesAsync();

        (await _sut.ObtenerParaVentaPorCodigoBarrasAsync("222999")).Should().BeNull();
        var otro = new Articulo { CodigoBarras = "333", Descripcion = "Goma" };
        otro.ReemplazarCodigosAdicionales(["222999"]);
        _context.Articulos.Add(otro);
        await _context.SaveChangesAsync();
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConPaginacion_RetornaCantidadSolicitadaYTotalesGlobales()
    {
        // Arrange
        var idRubro = await IdRubroAsync();
        var cat1 = Categoria.Crear("Librería", idRubro);
        var cat2 = Categoria.Crear("Tecnología", idRubro);
        _context.Categorias.AddRange(cat1, cat2);
        await _context.SaveChangesAsync();

        var articulos = new List<Articulo>
        {
            new() { CodigoBarras = "111", Descripcion = "Cuaderno A4", CostoReposicion = 100, PorcentajeGanancia = 50, PrecioVenta = 150, StockActual = 2, StockMinimo = 5, EsServicio = false },
            new() { CodigoBarras = "222", Descripcion = "Lapicera Azul", CostoReposicion = 50, PorcentajeGanancia = 40, PrecioVenta = 70, StockActual = 20, StockMinimo = 10, EsServicio = false },
            new() { CodigoBarras = "333", Descripcion = "Regla 30cm", CostoReposicion = 80, PorcentajeGanancia = 50, PrecioVenta = 120, StockActual = 1, StockMinimo = 3, EsServicio = false },
            new() { CodigoBarras = "444", Descripcion = "Pendrive 32GB", CostoReposicion = 500, PorcentajeGanancia = 30, PrecioVenta = 650, StockActual = 4, StockMinimo = 2, EsServicio = false },
            new() { CodigoBarras = null, Descripcion = "Servicio de Fotocopia", CostoReposicion = 10, PorcentajeGanancia = 100, PrecioVenta = 20, StockActual = 0, StockMinimo = 0, EsServicio = true }
        };
        articulos[0].Clasificar(cat1.Id, OrigenClasificacionEnum.Manual, null, null);
        articulos[1].Clasificar(cat1.Id, OrigenClasificacionEnum.Manual, null, null);
        articulos[2].Clasificar(cat1.Id, OrigenClasificacionEnum.Manual, null, null);
        articulos[3].Clasificar(cat2.Id, OrigenClasificacionEnum.Manual, null, null);
        _context.Articulos.AddRange(articulos);
        await _context.SaveChangesAsync();

        var consulta = new ConsultaArticulosDto
        {
            Pagina = 1,
            TamanoPagina = 2
        };

        // Act
        var resultado = await _sut.ObtenerArticulosPaginadosAsync(consulta);

        // Assert
        resultado.Items.Should().HaveCount(2);
        resultado.TotalRegistros.Should().Be(5);
        resultado.TotalArticulos.Should().Be(5);
        resultado.TotalAlertasStock.Should().Be(2); // Cuaderno (2 <= 5) y Regla (1 <= 3). El servicio no tiene stock bajo.
        resultado.PaginaActual.Should().Be(1);
        resultado.TamanoPagina.Should().Be(2);
        resultado.TotalPaginas.Should().Be(3);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConFiltroBusqueda_FiltraPorCodigoYDescripcion()
    {
        // Arrange
        _context.Articulos.AddRange(
            new Articulo { CodigoBarras = "7791234567890", Descripcion = "Resma A4 500H", CostoReposicion = 3000, PorcentajeGanancia = 40, PrecioVenta = 4200, StockActual = 10, StockMinimo = 5, EsServicio = false },
            new Articulo { CodigoBarras = "7799999999999", Descripcion = "Tijera Escolar", CostoReposicion = 200, PorcentajeGanancia = 50, PrecioVenta = 300, StockActual = 8, StockMinimo = 2, EsServicio = false }
        );
        await _context.SaveChangesAsync();

        // Act - Buscar por código
        var resCodigo = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "12345" });
        // Act - Buscar por descripción
        var resDesc = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "Tijera" });

        // Assert
        resCodigo.Items.Should().ContainSingle(a => a.Descripcion == "Resma A4 500H");
        resDesc.Items.Should().ContainSingle(a => a.Descripcion == "Tijera Escolar");
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConSinStockYStockBajo_RetornaExclusivamenteAlertas()
    {
        // Arrange
        _context.Articulos.AddRange(
            new Articulo { CodigoBarras = "101", Descripcion = "Articulo Critico", CostoReposicion = 100, PorcentajeGanancia = 50, PrecioVenta = 150, StockActual = 1, StockMinimo = 5, EsServicio = false },
            new Articulo { CodigoBarras = "102", Descripcion = "Articulo Normal", CostoReposicion = 100, PorcentajeGanancia = 50, PrecioVenta = 150, StockActual = 20, StockMinimo = 5, EsServicio = false }
        );
        await _context.SaveChangesAsync();

        // Act
        var res = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto
        {
            EstadosStock = [FiltroStockArticuloEnum.SinStock, FiltroStockArticuloEnum.StockBajo]
        });

        // Assert
        res.Items.Should().ContainSingle(a => a.Descripcion == "Articulo Critico");
        res.TotalRegistros.Should().Be(1);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConVariasCategorias_IncluyeLasDeTodasYUnaSolaAcota()
    {
        // Arrange: Escolar con dos categorías, Oficina con una y un artículo sin categoría. Filtrar por rubro es pasar
        // todas las categorías del rubro.
        var escolar = Rubro.Crear("Escolar");
        var oficina = Rubro.Crear("Oficina");
        _context.Rubros.AddRange(escolar, oficina);
        await _context.SaveChangesAsync();

        var cuadernos = Categoria.Crear("Cuadernos", escolar.Id);
        var lapices = Categoria.Crear("Lápices", escolar.Id);
        var resmas = Categoria.Crear("Resmas", oficina.Id);
        _context.Categorias.AddRange(cuadernos, lapices, resmas);
        await _context.SaveChangesAsync();

        var cuaderno = CrearArticulo("Cuaderno A4");
        var lapiz = CrearArticulo("Lápiz HB");
        var resma = CrearArticulo("Resma A4");
        var sinCategoria = CrearArticulo("Señalador");
        cuaderno.Clasificar(cuadernos.Id, OrigenClasificacionEnum.Manual, null, null);
        lapiz.Clasificar(lapices.Id, OrigenClasificacionEnum.Manual, null, null);
        resma.Clasificar(resmas.Id, OrigenClasificacionEnum.Manual, null, null);
        _context.Articulos.AddRange(cuaderno, lapiz, resma, sinCategoria);
        await _context.SaveChangesAsync();

        // Act
        var delRubro = await _sut.ObtenerArticulosPaginadosAsync(
            new ConsultaArticulosDto { IdsCategoria = [cuadernos.Id, lapices.Id] });
        var unaCategoria = await _sut.ObtenerArticulosPaginadosAsync(
            new ConsultaArticulosDto { IdsCategoria = [lapices.Id] });

        // Assert
        delRubro.Items.Select(a => a.Descripcion).Should().Equal("Cuaderno A4", "Lápiz HB");
        delRubro.TotalRegistros.Should().Be(2, "el conteo filtrado también se resuelve con la lista de categorías");
        unaCategoria.Items.Should().ContainSingle().Which.Descripcion.Should().Be("Lápiz HB");
    }

    [Fact]
    public async Task BuscarParaVentaAsync_MasCoincidenciasQueElLimite_DevuelveLasPrimerasPorDescripcionSinTracking()
    {
        // Arrange
        _context.Articulos.AddRange(
            CrearArticulo("Lápiz HB", codigoBarras: "501"),
            CrearArticulo("Lápiz 2B", codigoBarras: "502"),
            CrearArticulo("Lápiz de color", codigoBarras: "503"),
            CrearArticulo("Goma", codigoBarras: "504"));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.BuscarParaVentaAsync("Lápiz", limite: 2);

        // Assert: el límite y el orden se aplican en SQL; el contexto no queda siguiendo entidades
        resultado.Select(a => a.Descripcion).Should().Equal("Lápiz 2B", "Lápiz de color");
        _context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task BuscarParaVentaAsync_ConPalabrasSalteadas_EncuentraYOrdenaPorCercania()
    {
        // Arrange
        _context.Articulos.AddRange(
            CrearArticulo("Carpeta gris c/c Laprida", codigoBarras: "701"),
            CrearArticulo("Block Carpeta gris Laprida", codigoBarras: "702"),
            CrearArticulo("Carpeta gris Laprida oficio", codigoBarras: "703"),
            CrearArticulo("Carpeta azul Laprida", codigoBarras: "704"));
        await _context.SaveChangesAsync();

        // Act
        var resultado = await _sut.BuscarParaVentaAsync("carpeta  gris laprida", 10);
        var pagina = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "laprida gris" });

        // Assert: primero la frase al comienzo, después la frase en el medio, después las palabras salteadas
        resultado.Select(a => a.Descripcion).Should().Equal(
            "Carpeta gris Laprida oficio", "Block Carpeta gris Laprida", "Carpeta gris c/c Laprida");
        pagina.TotalRegistros.Should().Be(3);
    }

    [Fact]
    public async Task BuscarParaVentaAsync_ConComodinesONumerosSueltos_NoCoincideDeMas()
    {
        // Arrange
        _context.Articulos.AddRange(
            CrearArticulo("Cuaderno 48 hojas", codigoBarras: "801"),
            CrearArticulo("Cuaderno 96 hojas", codigoBarras: "779480001"),
            CrearArticulo("Descuento 50% promo", codigoBarras: "803"));
        await _context.SaveChangesAsync();

        // Act
        var porNumero = await _sut.BuscarParaVentaAsync("cuaderno 48", 10);
        var porPorcentaje = await _sut.BuscarParaVentaAsync("%", 10);

        // Assert
        porNumero.Select(a => a.Descripcion).Should().Equal("Cuaderno 48 hojas");
        porPorcentaje.Select(a => a.Descripcion).Should().Equal("Descuento 50% promo");
    }

    [Fact]
    public async Task BuscarParaVincularAsync_PorCodigoAdicional_EncuentraElArticuloSinTracking()
    {
        // Arrange
        var articulo = new Articulo { CodigoBarras = "111", Descripcion = "Lapicera", PrecioVenta = 100 };
        articulo.ReemplazarCodigosAdicionales(["222999"]);
        _context.Articulos.AddRange(articulo, CrearArticulo("Cuaderno"));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.BuscarParaVincularAsync(" 222999 ", 10);

        // Assert
        resultado.Should().ContainSingle().Which.IdArticulo.Should().Be(articulo.Id);
        _context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task BuscarParaVincularAsync_MasCoincidenciasQueElLimite_ElCodigoExactoVaPrimero()
    {
        // Arrange: por descripción, "Zócalo" quedaría último y fuera del límite
        _context.Articulos.AddRange(
            CrearArticulo("48 hojas rayado"),
            CrearArticulo("Cuaderno 48 hojas"),
            new Articulo { CodigoBarras = "48", Descripcion = "Zócalo", PrecioVenta = 100 });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.BuscarParaVincularAsync("48", limite: 2);

        // Assert
        resultado.Select(a => a.Descripcion).Should().Equal("Zócalo", "48 hojas rayado");
    }

    [Fact]
    public async Task BuscarParaVincularAsync_SinTermino_DevuelveLosPrimerosPorDescripcionIncluidosLosInactivos()
    {
        // Arrange
        var inactivo = CrearArticulo("Agenda");
        inactivo.CambiarEstadoActivo(false);
        _context.Articulos.AddRange(CrearArticulo("Cuaderno"), CrearArticulo("Borrador"), inactivo);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.BuscarParaVincularAsync(null, limite: 2);

        // Assert
        resultado.Select(a => a.Descripcion).Should().Equal("Agenda", "Borrador");
    }

    [Fact]
    public async Task BuscarParaCompraAsync_ConServiciosYDerivadas_SoloDevuelveArticulosComprables()
    {
        // Arrange
        var origen = CrearArticulo("Resma A4", codigoBarras: "601");
        var servicio = CrearArticulo("Resma servicio de corte", esServicio: true);
        _context.Articulos.AddRange(origen, servicio);
        await _context.SaveChangesAsync();

        var derivada = CrearArticulo("Resma A4 por hoja");
        derivada.DefinirComoPresentacionDe(origen, 500, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(derivada);
        await _context.SaveChangesAsync();

        // El dominio no deja vincular un servicio al catálogo de un proveedor; el origen sí
        var proveedor = await SembrarProveedorAsync("Distribuidora Sur", "20111111112");
        await VincularAsync(proveedor, "P-1", origen);
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.BuscarParaCompraAsync("Resma", proveedor.Id, limite: 10);

        // Assert: costo, markup y precio vienen en la misma proyección; el contexto no sigue entidades
        var unico = resultado.Should().ContainSingle().Which;
        unico.IdArticulo.Should().Be(origen.Id);
        unico.CostoReposicion.Should().Be(100m);
        unico.PorcentajeGanancia.Should().Be(50m);
        unico.PrecioVenta.Should().Be(150m);
        _context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task BuscarParaCompraAsync_ConArticulosDeOtroProveedorOSinVincular_SoloDevuelveLosDelProveedor()
    {
        // Arrange: tres resmas; una vendida por cada proveedor y otra sin ningún vínculo
        var delSur = CrearArticulo("Resma Sur", codigoBarras: "701");
        var delNorte = CrearArticulo("Resma Norte", codigoBarras: "702");
        var sinVinculo = CrearArticulo("Resma suelta", codigoBarras: "703");
        _context.Articulos.AddRange(delSur, delNorte, sinVinculo);
        await _context.SaveChangesAsync();

        var sur = await SembrarProveedorAsync("Distribuidora Sur", "20111111112");
        var norte = await SembrarProveedorAsync("Distribuidora Norte", "20123456786");
        await VincularAsync(sur, "S-1", delSur);
        await VincularAsync(norte, "N-1", delNorte);
        _context.ChangeTracker.Clear();

        // Act
        var deSur = await _sut.BuscarParaCompraAsync("Resma", sur.Id, limite: 10);
        var deNorte = await _sut.BuscarParaCompraAsync("Resma", norte.Id, limite: 10);

        // Assert
        deSur.Should().ContainSingle().Which.IdArticulo.Should().Be(delSur.Id);
        deNorte.Should().ContainSingle().Which.IdArticulo.Should().Be(delNorte.Id);
    }

    [Fact]
    public async Task BuscarParaCompraAsync_ConElNombreOCodigoDelProveedor_EncuentraElArticuloVinculado()
    {
        // Arrange
        var articulo = CrearArticulo("Resma A4", codigoBarras: "801");
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        var proveedor = await SembrarProveedorAsync("Distribuidora Sur", "20111111112");
        await VincularAsync(proveedor, "ZX-77", articulo);
        _context.ChangeTracker.Clear();

        // Act
        var porCodigoDelProveedor = await _sut.BuscarParaCompraAsync("ZX-77", proveedor.Id, limite: 10);
        var porCodigoDeBarras = await _sut.ObtenerParaCompraPorCodigosAsync(["801", "999"]);

        // Assert
        porCodigoDelProveedor.Should().ContainSingle().Which.IdArticulo.Should().Be(articulo.Id);
        porCodigoDeBarras.Should().ContainSingle().Which.Key.Should().Be("801");
    }

    [Fact]
    public async Task ObtenerParaVentaPorCodigoBarrasAsync_CodigoExacto_DevuelveSoloEseArticulo()
    {
        // Arrange
        _context.Articulos.AddRange(
            CrearArticulo("Resma A4", codigoBarras: "7791234567890"),
            CrearArticulo("Resma Oficio", codigoBarras: "77912345678901"));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerParaVentaPorCodigoBarrasAsync("7791234567890");
        var inexistente = await _sut.ObtenerParaVentaPorCodigoBarrasAsync("000");

        // Assert
        resultado!.Descripcion.Should().Be("Resma A4");
        inexistente.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerDisponibilidadAsync_PresentacionYArticuloBorrado_DevuelveDatosDelOrigenYExcluyeElBorrado()
    {
        // Arrange
        var pack = CrearArticulo("Sobre (pack x100)", stock: 4);
        var borrado = CrearArticulo("Cuaderno discontinuado", stock: 9);
        _context.Articulos.AddRange(pack, borrado);
        await _context.SaveChangesAsync();

        var unidad = CrearArticulo("Sobre (unidad)", stock: 2);
        unidad.DefinirComoPresentacionDe(pack, 100, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(unidad);
        borrado.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerDisponibilidadAsync([unidad.Id, pack.Id, borrado.Id]);

        // Assert
        resultado.Should().HaveCount(2);
        var disponibilidadUnidad = resultado.Single(d => d.IdArticulo == unidad.Id);
        disponibilidadUnidad.StockActual.Should().Be(2);
        disponibilidadUnidad.DescripcionOrigen.Should().Be("Sobre (pack x100)");
        disponibilidadUnidad.UnidadesPorOrigen.Should().Be(100);
        disponibilidadUnidad.StockOrigen.Should().Be(4);
        resultado.Single(d => d.IdArticulo == pack.Id).StockOrigen.Should().BeNull();
        _context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task ObtenerDisponibilidadAsync_OrigenDadoDeBaja_DevuelveElOrigenNulo()
    {
        // Arrange: la regla 8 de RF-21 impide esta situación desde la aplicación, pero la consulta no debe
        // ofrecer fraccionar un origen borrado si los datos llegaran a quedar así.
        var pack = CrearArticulo("Sobre (pack x100)", stock: 4);
        _context.Articulos.Add(pack);
        await _context.SaveChangesAsync();

        var unidad = CrearArticulo("Sobre (unidad)", stock: 0);
        unidad.DefinirComoPresentacionDe(pack, 100, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(unidad);
        pack.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerDisponibilidadAsync([unidad.Id]);

        // Assert
        var disponibilidad = resultado.Should().ContainSingle().Subject;
        disponibilidad.DescripcionOrigen.Should().BeNull();
        disponibilidad.StockOrigen.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_TerminoSinAcentos_EncuentraLaDescripcionAcentuadaYRespetaLaEnie()
    {
        // Arrange: ARTICULOS.descripcion usa Modern_Spanish_CI_AI (la misma columna que busca el POS)
        _context.Articulos.AddRange(
            new Articulo { Descripcion = "Lápiz Negro HB", CostoReposicion = 100, PorcentajeGanancia = 50, PrecioVenta = 150, StockActual = 10, StockMinimo = 1 },
            new Articulo { Descripcion = "Agenda Año 2027", CostoReposicion = 100, PorcentajeGanancia = 50, PrecioVenta = 150, StockActual = 10, StockMinimo = 1 });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var sinAcentos = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "lapiz negro" });
        var conEnie = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "año" });
        var sinEnie = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { TerminoBusqueda = "ano" });

        // Assert
        sinAcentos.Items.Should().ContainSingle(a => a.Descripcion == "Lápiz Negro HB");
        conEnie.Items.Should().ContainSingle(a => a.Descripcion == "Agenda Año 2027");
        sinEnie.Items.Should().BeEmpty("en castellano la ñ es una letra distinta de la n");
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConDescripcionesIguales_DesempataPorIdYPaginaSinRepetir()
    {
        // Arrange
        var a1 = CrearArticulo("Cuaderno");
        var a2 = CrearArticulo("Cuaderno");
        var a3 = CrearArticulo("Cuaderno");
        _context.Articulos.AddRange(a1, a2, a3);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var pag1 = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { Pagina = 1, TamanoPagina = 2 });
        var pag2 = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { Pagina = 2, TamanoPagina = 2 });

        // Assert
        pag1.Items.Select(i => i.IdArticulo).Should().Equal(a1.Id, a2.Id);
        pag2.Items.Select(i => i.IdArticulo).Should().Equal(a3.Id);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_SinCategoriaNiMarca_UsaNombresPorDefectoYProveedorNulo()
    {
        // Arrange
        _context.Articulos.Add(CrearArticulo("Huérfano"));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var item = (await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto())).Items.Single();

        // Assert
        item.CategoriaNombre.Should().Be("Sin categoría");
        item.MarcaNombre.Should().Be("Sin marca");
        item.ProveedorNombre.Should().BeNull();
        item.CodigoProveedor.Should().BeNull();
        item.CostoCatalogoProveedor.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConCategoriaMarcaYProveedor_ProyectaLosNombres()
    {
        // Arrange
        var categoria = Categoria.Crear("Papelería", await IdRubroAsync());
        var marca = Marca.Crear("Rivadavia");
        var proveedor = Proveedor.Crear("Distribuidora Sur", "30-12345678-1");
        _context.AddRange(categoria, marca, proveedor);
        await _context.SaveChangesAsync();

        var catalogo = new CatalogoProveedor
        {
            IdProveedor = proveedor.Id,
            CodigoProveedor = "P-1",
            DescripcionProveedor = "Cuaderno proveedor",
            CostoReposicion = 77m
        };
        _context.CatalogosProveedores.Add(catalogo);
        await _context.SaveChangesAsync();

        var articulo = CrearArticulo("Cuaderno Rivadavia");
        articulo.Clasificar(categoria.Id, OrigenClasificacionEnum.Manual, marca.Id, OrigenClasificacionEnum.Manual);
        catalogo.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(catalogo, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(articulo);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var item = (await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto())).Items.Single();

        // Assert
        item.CategoriaNombre.Should().Be("Papelería");
        item.MarcaNombre.Should().Be("Rivadavia");
        item.ProveedorNombre.Should().Be("Distribuidora Sur");
        item.CodigoProveedor.Should().Be("P-1");
        item.DescripcionProveedor.Should().Be("Cuaderno proveedor");
        item.CostoCatalogoProveedor.Should().Be(77m);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_FiltroPorProveedor_IncluyeFuentesAdicionalesYPresentaciones()
    {
        // Arrange (Track 4.3, K5): Norte es la principal de "Lápiz" y una fuente adicional de "Cuaderno"; "Unidad" es
        // una presentación derivada del cuaderno y "Artesanal" no tiene fuentes.
        var sur = Proveedor.Crear("Distribuidora Sur", "30-12345678-1");
        var norte = Proveedor.Crear("Mayorista Norte", "30-50001091-2");
        var cuadernoSur = new CatalogoProveedor { Proveedor = sur, CodigoProveedor = "S-1", DescripcionProveedor = "Cuaderno", CostoReposicion = 100m };
        var cuadernoNorte = new CatalogoProveedor { Proveedor = norte, CodigoProveedor = "N-1", DescripcionProveedor = "Cuaderno", CostoReposicion = 90m };
        var lapizNorte = new CatalogoProveedor { Proveedor = norte, CodigoProveedor = "N-2", DescripcionProveedor = "Lápiz", CostoReposicion = 10m };
        _context.AddRange(cuadernoSur, cuadernoNorte, lapizNorte);
        await _context.SaveChangesAsync();

        var cuaderno = CrearArticulo("Cuaderno");
        cuadernoSur.AsignarArticulo(cuaderno);
        cuaderno.MarcarFuentePrincipal(cuadernoSur, RedondeoPrecioEnum.EnteroMasCercano);
        cuadernoNorte.AsignarArticulo(cuaderno);
        var lapiz = CrearArticulo("Lápiz");
        lapizNorte.AsignarArticulo(lapiz);
        lapiz.MarcarFuentePrincipal(lapizNorte, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.AddRange(cuaderno, lapiz, CrearArticulo("Artesanal"));
        await _context.SaveChangesAsync();
        var unidad = CrearArticulo("Unidad");
        unidad.DefinirComoPresentacionDe(cuaderno, 10, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(unidad);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var deNorte = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { IdsProveedor = [norte.Id] });
        var sinFuentes = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { IdsProveedor = [ConsultaArticulosDto.IdProveedorManual] });

        // Assert
        deNorte.Items.Select(i => i.Descripcion).Should().BeEquivalentTo("Cuaderno", "Lápiz", "Unidad");
        sinFuentes.Items.Select(i => i.Descripcion).Should().Equal("Artesanal");
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_DosMarcas_DevuelveLosArticulosDeAmbasYExcluyeLosDemas()
    {
        // Arrange
        var rivadavia = Marca.Crear("Rivadavia");
        var faber = Marca.Crear("Faber");
        var bic = Marca.Crear("Bic");
        _context.Marcas.AddRange(rivadavia, faber, bic);
        await _context.SaveChangesAsync();

        var cuaderno = CrearArticulo("Cuaderno");
        var lapiz = CrearArticulo("Lápiz");
        var birome = CrearArticulo("Birome");
        var sinMarca = CrearArticulo("Señalador");
        cuaderno.Clasificar(null, null, rivadavia.Id, OrigenClasificacionEnum.Manual);
        lapiz.Clasificar(null, null, faber.Id, OrigenClasificacionEnum.Manual);
        birome.Clasificar(null, null, bic.Id, OrigenClasificacionEnum.Manual);
        _context.Articulos.AddRange(cuaderno, lapiz, birome, sinMarca);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerArticulosPaginadosAsync(
            new ConsultaArticulosDto { IdsMarca = [rivadavia.Id, faber.Id] });

        // Assert
        resultado.Items.Select(a => a.Descripcion).Should().Equal("Cuaderno", "Lápiz");
        resultado.TotalRegistros.Should().Be(2);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ListasVacias_NoFiltra()
    {
        // Arrange
        _context.Articulos.AddRange(
            CrearArticulo("Cuaderno"),
            CrearArticulo("Lápiz", stock: 0),
            CrearArticulo("Fotocopia", esServicio: true));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto
        {
            IdsCategoria = [],
            IdsMarca = [],
            IdsProveedor = [],
            EstadosStock = []
        });

        // Assert
        resultado.Items.Should().HaveCount(3);
        resultado.TotalRegistros.Should().Be(resultado.TotalArticulos);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_SoloManual_IncluyePresentacionesSinFuenteYArticulosConLaFuenteDadaDeBaja()
    {
        // Arrange: la única fuente de "Regla" está dada de baja, y "Artesanal suelto" deriva de un artículo sin fuentes
        var baja = new CatalogoProveedor
        {
            Proveedor = Proveedor.Crear("Distribuidora Sur", "30-12345678-1"),
            CodigoProveedor = "S-1",
            DescripcionProveedor = "Regla",
            CostoReposicion = 10m
        };
        var artesanal = CrearArticulo("Artesanal");
        var regla = CrearArticulo("Regla");
        _context.Add(baja);
        _context.Articulos.AddRange(artesanal, regla);
        await _context.SaveChangesAsync();
        var suelto = CrearArticulo("Artesanal suelto");
        suelto.DefinirComoPresentacionDe(artesanal, 10, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.Add(suelto);
        baja.AsignarArticulo(regla);
        baja.MarkAsDeleted();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerArticulosPaginadosAsync(
            new ConsultaArticulosDto { IdsProveedor = [ConsultaArticulosDto.IdProveedorManual] });

        // Assert
        resultado.Items.Select(a => a.Descripcion).Should().Equal("Artesanal", "Artesanal suelto", "Regla");
        resultado.TotalRegistros.Should().Be(3);
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ManualYUnDistribuidor_CombinaAmbosConO()
    {
        // Arrange: Cuaderno (fuentes Sur y Norte), Lápiz (solo Oeste) y Artesanal (sin fuentes).
        var (_, idCatalogoSur, _) = await SembrarCuadernoConFuentesAsync();
        var idSur = await _context.CatalogosProveedores.Where(c => c.Id == idCatalogoSur).Select(c => c.IdProveedor).SingleAsync();
        var idOeste = await _context.Proveedores.Where(p => p.RazonSocial == "Librería Oeste").Select(p => p.Id).SingleAsync();
        _context.ChangeTracker.Clear();

        // Act
        var manualYSur = await _sut.ObtenerArticulosPaginadosAsync(
            new ConsultaArticulosDto { IdsProveedor = [ConsultaArticulosDto.IdProveedorManual, idSur] });
        var manualYOeste = await _sut.ObtenerArticulosPaginadosAsync(
            new ConsultaArticulosDto { IdsProveedor = [ConsultaArticulosDto.IdProveedorManual, idOeste] });

        // Assert
        manualYSur.Items.Select(a => a.Descripcion).Should().BeEquivalentTo("Cuaderno", "Artesanal");
        manualYOeste.Items.Select(a => a.Descripcion).Should().BeEquivalentTo("Lápiz", "Artesanal");
    }

    [Theory]
    [InlineData(FiltroStockArticuloEnum.SinStock, "Sin stock")]
    [InlineData(FiltroStockArticuloEnum.StockBajo, "Stock bajo")]
    [InlineData(FiltroStockArticuloEnum.ConStock, "Con stock")]
    [InlineData(FiltroStockArticuloEnum.SinAviso, "Pack sin aviso")]
    public async Task ObtenerArticulosPaginadosAsync_UnEstadoDeStock_DevuelveSoloSuProductoYNuncaElServicio(
        FiltroStockArticuloEnum estado,
        string descripcionEsperada)
    {
        // Arrange
        var packSinAviso = CrearArticulo("Pack sin aviso", stock: 0, stockMinimo: 5);
        packSinAviso.CambiarAvisoStockBajo(false);
        _context.Articulos.AddRange(
            packSinAviso,
            CrearArticulo("Sin stock", stock: 0, stockMinimo: 5),
            CrearArticulo("Stock bajo", stock: 2, stockMinimo: 5),
            CrearArticulo("Con stock", stock: 20, stockMinimo: 5),
            CrearArticulo("Fotocopia", stock: 0, stockMinimo: 0, esServicio: true));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { EstadosStock = [estado] });

        // Assert
        resultado.Items.Should().ContainSingle().Which.Descripcion.Should().Be(descripcionEsperada);
        resultado.TotalRegistros.Should().Be(1);
        resultado.TotalAlertasStock.Should().Be(2);
    }

    [Fact]
    public async Task ArticuloInactivo_NoSeOfreceEnVentaNiEnElCatalogo_YSoloApareceAlPedirInactivos()
    {
        // Arrange
        var inactivo = CrearArticulo("Lapicera inactiva", codigoBarras: "111", stock: 0, stockMinimo: 5);
        inactivo.ReemplazarCodigosAdicionales(["222"]);
        inactivo.CambiarEstadoActivo(false);
        _context.Articulos.AddRange(inactivo, CrearArticulo("Lapicera activa", codigoBarras: "333", stock: 20));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var catalogo = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto());
        var inactivos = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto { SoloInactivos = true });
        var busqueda = await _sut.BuscarParaVentaAsync("Lapicera", 10);

        // Assert
        catalogo.Items.Should().ContainSingle().Which.Descripcion.Should().Be("Lapicera activa");
        catalogo.TotalArticulos.Should().Be(1);
        catalogo.TotalAlertasStock.Should().Be(0);
        inactivos.Items.Should().ContainSingle().Which.EstaActivo.Should().BeFalse();
        busqueda.Should().ContainSingle().Which.Descripcion.Should().Be("Lapicera activa");
        (await _sut.ObtenerParaVentaPorCodigoBarrasAsync("111")).Should().BeNull();
        (await _sut.ObtenerParaVentaPorCodigoBarrasAsync("222")).Should().BeNull();
        (await _sut.ObtenerParaVentaPorCodigoBarrasAsync("333")).Should().NotBeNull();
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_CategoriaYEstadoDeStock_CombinaLosFiltrosConY()
    {
        // Arrange
        var idRubro = await IdRubroAsync();
        var cuadernos = Categoria.Crear("Cuadernos", idRubro);
        var lapices = Categoria.Crear("Lápices", idRubro);
        _context.Categorias.AddRange(cuadernos, lapices);
        await _context.SaveChangesAsync();

        var cuadernoAgotado = CrearArticulo("Cuaderno agotado", stock: 0);
        var cuadernoConStock = CrearArticulo("Cuaderno con stock", stock: 20);
        var lapizAgotado = CrearArticulo("Lápiz agotado", stock: 0);
        cuadernoAgotado.Clasificar(cuadernos.Id, OrigenClasificacionEnum.Manual, null, null);
        cuadernoConStock.Clasificar(cuadernos.Id, OrigenClasificacionEnum.Manual, null, null);
        lapizAgotado.Clasificar(lapices.Id, OrigenClasificacionEnum.Manual, null, null);
        _context.Articulos.AddRange(cuadernoAgotado, cuadernoConStock, lapizAgotado);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var resultado = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto
        {
            IdsCategoria = [cuadernos.Id],
            EstadosStock = [FiltroStockArticuloEnum.SinStock]
        });

        // Assert
        resultado.Items.Should().ContainSingle().Which.Descripcion.Should().Be("Cuaderno agotado");
        resultado.TotalRegistros.Should().Be(1);
    }

    [Fact]
    public async Task ObtenerFuentesAsync_ConVariasFuentes_OrdenaPorCostoMarcaLaPrincipalYOmiteLasBajas()
    {
        // Arrange (Track 4.3, A-19): Sur es la principal (100), Norte una adicional más barata (90), Este una adicional
        // dada de baja (50) y Oeste es fuente de otro artículo.
        var (cuaderno, sur, norte) = await SembrarCuadernoConFuentesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var fuentes = await _sut.ObtenerFuentesAsync(cuaderno);

        // Assert
        fuentes.Select(f => f.IdCatalogoProveedor).Should().Equal(norte, sur);
        fuentes.Select(f => f.EsPrincipal).Should().Equal(false, true);
        var principal = fuentes[1];
        principal.RazonSocialProveedor.Should().Be("Distribuidora Sur");
        principal.CodigoProveedor.Should().Be("S-1");
        principal.Descripcion.Should().Be("Cuaderno Sur");
        principal.CostoActual.Should().Be(100m);
        principal.FechaActualizacion.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));
        _context.ChangeTracker.Entries().Should().BeEmpty();
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_ConFuentes_CuentaPrincipalYAdicionalesSinLasBajas()
    {
        // Arrange
        await SembrarCuadernoConFuentesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var pagina = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto());

        // Assert
        pagina.Items.ToDictionary(i => i.Descripcion, i => i.CantidadFuentes)
            .Should().Equal(new Dictionary<string, int> { ["Cuaderno"] = 2, ["Lápiz"] = 1, ["Artesanal"] = 0 });
    }

    [Fact]
    public async Task ObtenerArticulosPaginadosAsync_FuenteParaPedir_EsLaPrincipalOLaMasBarataVigente()
    {
        // Arrange (Track 4.3, L4, paso 3c): el cuaderno pierde la principal; Este (50) es más barata pero está dada
        // de baja, así que se pide a Norte (90)
        var (idCuaderno, _, norte) = await SembrarCuadernoConFuentesAsync();
        var cuaderno = await _context.Articulos.SingleAsync(a => a.Id == idCuaderno);
        cuaderno.QuitarFuentePrincipal();
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        // Act
        var pagina = await _sut.ObtenerArticulosPaginadosAsync(new ConsultaArticulosDto());

        // Assert
        var porDescripcion = pagina.Items.ToDictionary(i => i.Descripcion);
        porDescripcion["Cuaderno"].IdCatalogoProveedor.Should().BeNull("pedir no convierte a la más barata en principal");
        porDescripcion["Cuaderno"].IdFuentePedido.Should().Be(norte);
        porDescripcion["Lápiz"].IdFuentePedido.Should().Be(porDescripcion["Lápiz"].IdCatalogoProveedor);
        porDescripcion["Artesanal"].IdFuentePedido.Should().BeNull();
    }

    /// <summary>
    /// "Cuaderno" con Sur (100) como principal, Norte (90) como adicional y Este (50) como adicional dada de baja;
    /// "Lápiz" con Oeste como principal; "Artesanal" sin fuentes.
    /// </summary>
    private async Task<(int Cuaderno, int Sur, int Norte)> SembrarCuadernoConFuentesAsync()
    {
        var sur = new CatalogoProveedor { Proveedor = Proveedor.Crear("Distribuidora Sur", "30-12345678-1"), CodigoProveedor = "S-1", DescripcionProveedor = "Cuaderno Sur", CostoReposicion = 100m };
        var norte = new CatalogoProveedor { Proveedor = Proveedor.Crear("Mayorista Norte", "30-50001091-2"), CodigoProveedor = "N-1", DescripcionProveedor = "Cuaderno Norte", CostoReposicion = 90m };
        var este = new CatalogoProveedor { Proveedor = Proveedor.Crear("Papelera Este", "30-87654321-0"), CodigoProveedor = "E-1", DescripcionProveedor = "Cuaderno Este", CostoReposicion = 50m };
        var oeste = new CatalogoProveedor { Proveedor = Proveedor.Crear("Librería Oeste", "30-11223344-6"), CodigoProveedor = "O-1", DescripcionProveedor = "Lápiz Oeste", CostoReposicion = 10m };
        _context.AddRange(sur, norte, este, oeste);
        await _context.SaveChangesAsync();

        var cuaderno = CrearArticulo("Cuaderno");
        sur.AsignarArticulo(cuaderno);
        cuaderno.MarcarFuentePrincipal(sur, RedondeoPrecioEnum.EnteroMasCercano);
        norte.AsignarArticulo(cuaderno);
        este.AsignarArticulo(cuaderno);
        var lapiz = CrearArticulo("Lápiz");
        oeste.AsignarArticulo(lapiz);
        lapiz.MarcarFuentePrincipal(oeste, RedondeoPrecioEnum.EnteroMasCercano);
        _context.Articulos.AddRange(cuaderno, lapiz, CrearArticulo("Artesanal"));
        await _context.SaveChangesAsync();

        este.MarkAsDeleted();
        await _context.SaveChangesAsync();
        return (cuaderno.Id, sur.Id, norte.Id);
    }

    private async Task<Proveedor> SembrarProveedorAsync(string razonSocial, string cuit)
    {
        var proveedor = Proveedor.Crear(razonSocial, cuit);
        _context.Proveedores.Add(proveedor);
        await _context.SaveChangesAsync();
        return proveedor;
    }

    // Un ítem del catálogo del proveedor, vinculado al artículo: es lo que lo convierte en "artículo de ese proveedor".
    private async Task VincularAsync(Proveedor proveedor, string codigoProveedor, Articulo articulo)
    {
        var item = new CatalogoProveedor
        {
            IdProveedor = proveedor.Id,
            CodigoProveedor = codigoProveedor,
            DescripcionProveedor = articulo.Descripcion,
            CostoReposicion = 100m
        };
        item.AsignarArticulo(articulo);
        _context.CatalogosProveedores.Add(item);
        await _context.SaveChangesAsync();
    }

    private static Articulo CrearArticulo(string descripcion, string? codigoBarras = null, int stock = 10, int stockMinimo = 1, bool esServicio = false)
    {
        return new Articulo
        {
            CodigoBarras = codigoBarras,
            Descripcion = descripcion,
            CostoReposicion = 100,
            PorcentajeGanancia = 50,
            PrecioVenta = 150,
            StockActual = stock,
            StockMinimo = stockMinimo,
            EsServicio = esServicio
        };
    }
}
