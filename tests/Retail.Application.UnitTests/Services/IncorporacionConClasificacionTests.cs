using System.Linq.Expressions;
using FluentAssertions;
using NSubstitute;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.Validators.Proveedores;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Incorporación a la tienda con la clasificación por ítem (Track 6.6, R-7): el servidor deriva el origen comparando lo
/// confirmado con lo sugerido (M-34).
/// </summary>
public class IncorporacionConClasificacionTests
{
    private const int IdSinCodigo = 9;

    private readonly ICatalogoProveedorQueryService _catalogo = Substitute.For<ICatalogoProveedorQueryService>();
    private readonly IRepository<Articulo> _articulos = Substitute.For<IRepository<Articulo>>();
    private readonly ProveedorService _servicio;
    private readonly List<Articulo> _agregados = new();

    public IncorporacionConClasificacionTests()
    {
        _catalogo.ObtenerPorIdsAsync(Arg.Any<IEnumerable<int>>(), Arg.Any<CancellationToken>())
            .Returns(llamada => llamada.Arg<IEnumerable<int>>()
                .Select(id => new CatalogoProveedor
                {
                    Id = id,
                    IdProveedor = 1,
                    CodigoProveedor = $"P-{id}",
                    CodigoBarras = id == IdSinCodigo ? null : $"779000000000{id}",
                    DescripcionProveedor = $"Producto {id}",
                    CostoReposicion = 100m
                })
                .ToList());
        _articulos.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Articulo>());
        _articulos.AddAsync(Arg.Do<Articulo>(_agregados.Add), Arg.Any<CancellationToken>());

        _servicio = new ProveedorService(
            Substitute.For<IRepository<Proveedor>>(),
            _catalogo,
            _articulos,
            Substitute.For<IUnitOfWork>(),
            Substitute.For<IExcelCatalogParser>(),
            new CrearProveedorValidator(),
            new ActualizarProveedorValidator(),
            new MapeoColumnasValidator(),
            new IncorporarCatalogoArticulosValidator(),
            new ConsultaCatalogoProveedorValidator(),
            new CrearItemCatalogoValidator(),
            ConfiguracionComercialConRedondeoEntero(),
            Substitute.For<IDiccionariosClasificacionQueryService>());
    }

    private static IConfiguracionComercialService ConfiguracionComercialConRedondeoEntero()
    {
        var configuracion = Substitute.For<IConfiguracionComercialService>();
        configuracion.ObtenerRedondeoPrecioAsync(Arg.Any<CancellationToken>()).Returns(RedondeoPrecioEnum.EnteroMasCercano);
        return configuracion;
    }

    [Fact]
    public async Task Incorporar_CodigoDeBarrasNuevo_SeSumaYConservaElDelProveedor()
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, CodigoBarrasNuevo = " 7791234567011 " });

        _agregados.Should().ContainSingle();
        _agregados[0].CodigoBarras.Should().Be("7790000000001");
        _agregados[0].CodigosAdicionales.Select(c => c.Codigo).Should().Equal("7791234567011");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("7790000000001")] // escaneó el mismo código que ya informa el proveedor
    public async Task Incorporar_SinCodigoDistintoAlDelProveedor_NaceSoloConEse(string? nuevo)
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, CodigoBarrasNuevo = nuevo });

        _agregados[0].CodigoBarras.Should().Be("7790000000001");
        _agregados[0].CodigosAdicionales.Should().BeEmpty();
    }

    [Fact]
    public async Task Incorporar_CodigoNuevoEnItemSinCodigo_QuedaComoPrincipal()
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto { IdCatalogo = IdSinCodigo, PorcentajeGanancia = 40m, CodigoBarrasNuevo = "7791234567011" });

        _agregados[0].CodigoBarras.Should().Be("7791234567011");
        _agregados[0].CodigosAdicionales.Should().BeEmpty();
    }

    [Fact]
    public async Task Incorporar_CodigoNuevoIgualAlDeOtroItemDelLote_LanzaDomainExceptionSinAgregar()
    {
        var accion = () => IncorporarAsync(
            new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, CodigoBarrasNuevo = "7790000000002" },
            new ItemIncorporacionArticuloDto { IdCatalogo = 2, PorcentajeGanancia = 40m });

        (await accion.Should().ThrowAsync<DomainException>()).WithMessage("*7790000000002*");
        _agregados.Should().BeEmpty();
    }

    [Fact]
    public async Task Incorporar_CodigoDeBarrasDeOtroArticulo_LanzaDomainExceptionQueLoNombra()
    {
        _articulos.FindAsync(Arg.Any<Expression<Func<Articulo, bool>>>(), false, Arg.Any<CancellationToken>())
            .Returns(new List<Articulo> { new() { Descripcion = "Goma de borrar", CodigoBarras = "7791234567011" } });

        var accion = () => IncorporarAsync(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, CodigoBarrasNuevo = "7791234567011" });

        (await accion.Should().ThrowAsync<DomainException>()).WithMessage("*Goma de borrar*");
        _agregados.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, OrigenClasificacionEnum.Manual)]
    [InlineData(3, OrigenClasificacionEnum.SugerenciaAceptada)]
    [InlineData(9, OrigenClasificacionEnum.SugerenciaCorregida)]
    public async Task Incorporar_CategoriaConfirmada_DerivaElOrigenDeLaSugerencia(int? sugerida, OrigenClasificacionEnum esperado)
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 1,
            PorcentajeGanancia = 40m,
            IdCategoria = 3,
            IdCategoriaSugerida = sugerida
        });

        var articulo = _agregados.Single();
        articulo.IdCategoria.Should().Be(3);
        articulo.OrigenCategoria.Should().Be(esperado);
    }

    [Fact]
    public async Task Incorporar_SinCategoriaPeseAUnaSugerencia_QuedaSinClasificar()
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, IdCategoriaSugerida = 3 });

        var articulo = _agregados.Single();
        articulo.IdCategoria.Should().BeNull();
        articulo.OrigenCategoria.Should().BeNull();
    }

    [Theory]
    [InlineData(null, OrigenClasificacionEnum.Manual)]
    [InlineData(7, OrigenClasificacionEnum.SugerenciaCorregida)]
    public async Task Incorporar_SinMarcaConfirmada_RegistraElOrigenConMarcaNula(int? sugerida, OrigenClasificacionEnum esperado)
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 1,
            PorcentajeGanancia = 40m,
            SinMarcaConfirmada = true,
            IdMarcaSugerida = sugerida
        });

        var articulo = _agregados.Single();
        articulo.IdMarca.Should().BeNull();
        articulo.OrigenMarca.Should().Be(esperado);
    }

    [Fact]
    public async Task Incorporar_MarcaAceptadaYOtraSinClasificar_CadaItemConSuOrigen()
    {
        await IncorporarAsync(
            new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, IdMarca = 7, IdMarcaSugerida = 7 },
            new ItemIncorporacionArticuloDto { IdCatalogo = 2, PorcentajeGanancia = 40m, IdMarcaSugerida = 7 });

        var aceptada = _agregados.Single(a => a.IdCatalogoProveedor == 1);
        aceptada.IdMarca.Should().Be(7);
        aceptada.OrigenMarca.Should().Be(OrigenClasificacionEnum.SugerenciaAceptada);

        var sinClasificar = _agregados.Single(a => a.IdCatalogoProveedor == 2);
        sinClasificar.IdMarca.Should().BeNull();
        sinClasificar.OrigenMarca.Should().BeNull();
    }

    [Fact]
    public async Task Incorporar_ConStockInicialYMinimo_ElArticuloNaceConEsasExistencias()
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 1,
            PorcentajeGanancia = 40m,
            StockInicial = 12,
            StockMinimo = 3
        });

        var articulo = _agregados.Single();
        articulo.StockActual.Should().Be(12);
        articulo.StockMinimo.Should().Be(3);
    }

    [Fact]
    public async Task Incorporar_SinIndicarStock_ConservaLosValoresPorDefecto()
    {
        await IncorporarAsync(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m });

        var articulo = _agregados.Single();
        articulo.StockActual.Should().Be(0);
        articulo.StockMinimo.Should().Be(ItemIncorporacionArticuloDto.StockMinimoPorDefecto);
    }

    [Fact]
    public async Task Incorporar_ConYSinAvisoDeStock_CadaArticuloNaceComoSeEligio()
    {
        await IncorporarAsync(
            new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m },
            new ItemIncorporacionArticuloDto { IdCatalogo = 2, PorcentajeGanancia = 40m, AvisaStockBajo = false });

        _agregados.Single(a => a.IdCatalogoProveedor == 1).AvisaStockBajo.Should().BeTrue();
        _agregados.Single(a => a.IdCatalogoProveedor == 2).AvisaStockBajo.Should().BeFalse();
    }

    private Task<ResultadoIncorporacionDto> IncorporarAsync(params ItemIncorporacionArticuloDto[] items)
    {
        return _servicio.IncorporarArticulosATiendaAsync(new IncorporarCatalogoArticulosDto { Items = items });
    }
}
