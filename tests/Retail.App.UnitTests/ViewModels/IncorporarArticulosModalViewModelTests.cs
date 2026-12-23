using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Retail.App.Services;
using Retail.App.ViewModels.Proveedores;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class IncorporarArticulosModalViewModelTests : IDisposable
{
    private readonly IncorporarArticulosModalViewModel _sut = new(
        Substitute.For<IClasificacionService>(),
        Substitute.For<ITerminoClasificacionService>(),
        Substitute.For<IEquivalenciaClasificacionService>(),
        Substitute.For<IRubroService>(),
        Substitute.For<ICurrentUserSession>(),
        NullLogger<IncorporarArticulosModalViewModel>.Instance);

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Inicializar_ConArticulos_CreaItemsConMargenGlobalYCalculaPrecioFinal()
    {
        // Arrange
        var categorias = new List<CategoriaDto> { new() { IdCategoria = 1, NombreCategoria = "Librería" } };
        var marcas = new List<MarcaDto> { new() { IdMarca = 1, NombreMarca = "Bic" } };
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 10, IdProveedor = 1, CodigoProveedor = "BIC-01", DescripcionProveedor = "Bolígrafo Azul", CostoReposicion = 1000m },
            new() { Id = 20, IdProveedor = 1, CodigoProveedor = "BIC-02", DescripcionProveedor = "Bolígrafo Negro", CostoReposicion = 2000m }
        };

        _sut.PorcentajeGananciaGlobal = 40m;

        // Act
        _sut.Inicializar(categorias, marcas, items);

        // Assert
        _sut.TotalArticulos.Should().Be(2);
        _sut.Items.Should().HaveCount(2);

        _sut.Items[0].IdCatalogo.Should().Be(10);
        _sut.Items[0].PorcentajeGanancia.Should().Be(40m);
        _sut.Items[0].PrecioVenta.Should().Be(1400m); // 1000 * 1.40 = 1400

        _sut.Items[1].IdCatalogo.Should().Be(20);
        _sut.Items[1].PorcentajeGanancia.Should().Be(40m);
        _sut.Items[1].PrecioVenta.Should().Be(2800m); // 2000 * 1.40 = 2800
    }

    [Fact]
    public void AplicarGananciaGlobal_ActualizaMargenYPrecioEnTodosLosItems()
    {
        // Arrange
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 1, IdProveedor = 1, CodigoProveedor = "A1", DescripcionProveedor = "Item 1", CostoReposicion = 500m },
            new() { Id = 2, IdProveedor = 1, CodigoProveedor = "A2", DescripcionProveedor = "Item 2", CostoReposicion = 1000m }
        };
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);

        // Act
        _sut.PorcentajeGananciaGlobal = 50m;
        _sut.AplicarGananciaGlobalCommand.Execute(null);

        // Assert
        _sut.Items[0].PorcentajeGanancia.Should().Be(50m);
        _sut.Items[0].PrecioVenta.Should().Be(750m); // 500 * 1.50 = 750

        _sut.Items[1].PorcentajeGanancia.Should().Be(50m);
        _sut.Items[1].PrecioVenta.Should().Be(1500m); // 1000 * 1.50 = 1500
    }

    [Fact]
    public void EditarMargenIndividual_ActualizaUnicamentePrecioDeEseItem()
    {
        // Arrange
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 1, IdProveedor = 1, CodigoProveedor = "A1", DescripcionProveedor = "Item 1", CostoReposicion = 1000m },
            new() { Id = 2, IdProveedor = 1, CodigoProveedor = "A2", DescripcionProveedor = "Item 2", CostoReposicion = 2000m }
        };
        _sut.PorcentajeGananciaGlobal = 40m;
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);

        // Act
        _sut.Items[0].PorcentajeGanancia = 25m;

        // Assert
        _sut.Items[0].PrecioVenta.Should().Be(1250m); // 1000 * 1.25 = 1250
        _sut.Items[1].PorcentajeGanancia.Should().Be(40m);
        _sut.Items[1].PrecioVenta.Should().Be(2800m); // Inalterado
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void MostrarGananciaGlobal_SegunLaCantidadDeArticulos_SoloConVarios(int cantidad, bool esperado)
    {
        // Arrange
        var items = Enumerable.Range(1, cantidad).Select(ItemConCodigo).ToList();

        // Act
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);

        // Assert
        _sut.MostrarGananciaGlobal.Should().Be(esperado);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObtenerDto_CodigoDeBarrasNuevo_LoLlevaConOSinSugerencias(bool sugerirClasificacion)
    {
        // Arrange
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), [ItemConCodigo(1), ItemConCodigo(2)]);
        _sut.SugerirClasificacion = sugerirClasificacion;

        // Act
        _sut.Items[0].CodigoBarrasNuevo = "7791234567011";
        var dto = _sut.ObtenerDto();

        // Assert
        dto.Items.Select(i => i.CodigoBarrasNuevo).Should().Equal("7791234567011", null);
    }

    [Fact]
    public void Aceptar_CodigoDeBarrasRepetidoEnLaLista_InformaElErrorYNoConfirma()
    {
        // Arrange
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), [ItemConCodigo(1), ItemConCodigo(2)]);
        _sut.Items[0].CodigoBarrasNuevo = "7790000000002";

        // Act
        _sut.AceptarCommand.Execute(null);

        // Assert
        _sut.MensajeError.Should().Contain("7790000000002");
        _sut.DialogResult.Should().BeFalse();
    }

    private static CatalogoProveedorDto ItemConCodigo(int id)
    {
        return new CatalogoProveedorDto
        {
            Id = id,
            IdProveedor = 1,
            CodigoProveedor = $"P{id}",
            CodigoBarras = $"779000000000{id}",
            DescripcionProveedor = $"Producto {id}",
            CostoReposicion = 100m
        };
    }

    [Fact]
    public void ObtenerDto_ConstruyeDtoConListaDeItemsIndividuales()
    {
        // Arrange
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 5, IdProveedor = 1, CodigoProveedor = "C1", DescripcionProveedor = "Cuaderno", CostoReposicion = 800m }
        };
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);
        _sut.Items[0].PorcentajeGanancia = 30m;
        _sut.SugerirClasificacion = false;
        _sut.CategoriaDelLote = new OpcionDiccionario(3, "Escolar");
        _sut.MarcaDelLote = new OpcionDiccionario(7, "Bic");

        // Act
        var dto = _sut.ObtenerDto();

        // Assert
        // La categoría y la marca del modal se aplican a cada ítem, sin sugerencia (Track 6.6, R-7).
        dto.Should().NotBeNull();
        dto.Items.Should().ContainSingle();
        dto.Items[0].Should().BeEquivalentTo(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 5,
            PorcentajeGanancia = 30m,
            IdCategoria = 3,
            IdMarca = 7
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObtenerDto_StockEditadoEnLaFila_LoLlevaConOSinSugerencias(bool sugerirClasificacion)
    {
        // Arrange
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 5, IdProveedor = 1, CodigoProveedor = "C1", DescripcionProveedor = "Cuaderno", CostoReposicion = 800m }
        };
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);
        _sut.SugerirClasificacion = sugerirClasificacion;
        _sut.Items[0].StockInicial = 12;
        _sut.Items[0].StockMinimo = 3;

        // Act
        var item = _sut.ObtenerDto().Items.Single();

        // Assert
        item.StockInicial.Should().Be(12);
        item.StockMinimo.Should().Be(3);
    }

    // ---------- Aviso de stock mínimo ----------

    private void InicializarConDosItems()
    {
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), new List<CatalogoProveedorDto>
        {
            new() { Id = 1, IdProveedor = 1, CodigoProveedor = "A1", DescripcionProveedor = "Item 1", CostoReposicion = 500m },
            new() { Id = 2, IdProveedor = 1, CodigoProveedor = "A2", DescripcionProveedor = "Item 2", CostoReposicion = 1000m }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObtenerDto_AvisoDesactivadoEnUnaFila_LoLlevaSoloEnEsaConOSinSugerencias(bool sugerirClasificacion)
    {
        InicializarConDosItems();
        _sut.SugerirClasificacion = sugerirClasificacion;
        _sut.Items[1].AvisaStockBajo = false;

        var items = _sut.ObtenerDto().Items;

        items.Select(i => i.AvisaStockBajo).Should().Equal(true, false);
    }

    [Fact]
    public void AvisaStockBajoEnTodos_SegunLasFilas_EsVerdaderoFalsoOIndeterminado()
    {
        InicializarConDosItems();
        using var monitor = _sut.Monitor();

        _sut.AvisaStockBajoEnTodos.Should().BeTrue();

        _sut.Items[0].AvisaStockBajo = false;
        _sut.AvisaStockBajoEnTodos.Should().BeNull();

        _sut.Items[1].AvisaStockBajo = false;
        _sut.AvisaStockBajoEnTodos.Should().BeFalse();
        monitor.Should().RaisePropertyChangeFor(vm => vm.AvisaStockBajoEnTodos);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AvisaStockBajoEnTodos_AlCambiarlo_CambiaTodasLasFilas(bool avisar)
    {
        InicializarConDosItems();
        _sut.Items[0].AvisaStockBajo = !avisar;

        _sut.AvisaStockBajoEnTodos = avisar;

        _sut.Items.Should().OnlyContain(i => i.AvisaStockBajo == avisar);
    }

    // ---------- Markup predeterminado y precio editable (bidireccional) ----------

    private void InicializarConUnItem(
        decimal costo,
        RedondeoPrecioEnum redondeo = RedondeoPrecioEnum.EnteroMasCercano,
        decimal porcentajePredeterminado = 40m)
    {
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 1, IdProveedor = 1, CodigoProveedor = "A1", DescripcionProveedor = "Item 1", CostoReposicion = costo }
        };
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items, redondeo, porcentajePredeterminado);
    }

    [Fact]
    public void Inicializar_ConPorcentajePredeterminado_LoUsaEnElGlobalYEnLasFilas()
    {
        InicializarConUnItem(1000m, porcentajePredeterminado: 25m);

        _sut.PorcentajeGananciaGlobal.Should().Be(25m);
        _sut.Items[0].PorcentajeGanancia.Should().Be(25m);
        _sut.Items[0].PrecioVenta.Should().Be(1250m);
    }

    [Fact]
    public void Inicializar_SinPorcentajePredeterminado_UsaElValorDeFabrica()
    {
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 1, IdProveedor = 1, CodigoProveedor = "A1", DescripcionProveedor = "Item 1", CostoReposicion = 1000m }
        };

        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);

        _sut.PorcentajeGananciaGlobal.Should().Be(40m);
        _sut.Items[0].PrecioVenta.Should().Be(1400m);
    }

    [Fact]
    public void Inicializar_UnaSegundaApertura_VuelveAlPorcentajeQueSePide()
    {
        InicializarConUnItem(1000m, porcentajePredeterminado: 25m);
        _sut.PorcentajeGananciaGlobal = 99m;

        InicializarConUnItem(1000m, porcentajePredeterminado: 30m);

        _sut.PorcentajeGananciaGlobal.Should().Be(30m);
    }

    [Fact]
    public void EditarPrecio_PrecioValido_DerivaElMarkupYConservaElPrecio()
    {
        InicializarConUnItem(1000m);

        _sut.Items[0].PrecioVenta = 1250m;

        _sut.Items[0].PorcentajeGanancia.Should().Be(25m);
        _sut.Items[0].PrecioVenta.Should().Be(1250m);
        _sut.Items[0].PrecioEsManual.Should().BeTrue();
    }

    [Fact]
    public void EditarPrecio_ConPoliticaDeRedondeoActiva_NoRedondeaNiElPrecioNiElMarkup()
    {
        // 833 → 1003 no es múltiplo de 100: la política es solo de precios calculados, no de lo que escribe la persona,
        // y el markup (20,4...%) conserva sus decimales.
        InicializarConUnItem(833m, RedondeoPrecioEnum.MultiploDe100Superior);

        _sut.Items[0].PrecioVenta = 1003m;

        _sut.Items[0].PrecioVenta.Should().Be(1003m);
        _sut.Items[0].PorcentajeGanancia.Should().Be(Articulo.CalcularPorcentajeGanancia(833m, 1003m));
        _sut.Items[0].PorcentajeGanancia.Should().NotBe(Math.Round(_sut.Items[0].PorcentajeGanancia, 2));
    }

    [Fact]
    public void EditarMarkup_DespuesDeUnPrecioManual_VuelveAlPrecioCalculadoConRedondeo()
    {
        InicializarConUnItem(1234m, RedondeoPrecioEnum.MultiploDe10Superior);
        _sut.Items[0].PrecioVenta = 1999m;

        _sut.Items[0].PorcentajeGanancia = 25m;

        // 1234 × 1,25 = 1542,5 → múltiplo de 10 superior.
        _sut.Items[0].PrecioVenta.Should().Be(1550m);
        _sut.Items[0].PrecioEsManual.Should().BeFalse();
    }

    [Fact]
    public void AplicarGananciaGlobal_DespuesDeUnPrecioManual_DescartaElPrecioManual()
    {
        InicializarConUnItem(1000m);
        _sut.Items[0].PrecioVenta = 1999m;

        _sut.PorcentajeGananciaGlobal = 50m;
        _sut.AplicarGananciaGlobalCommand.Execute(null);

        _sut.Items[0].PrecioVenta.Should().Be(1500m);
        _sut.Items[0].PrecioEsManual.Should().BeFalse();
    }

    [Fact]
    public void EditarPrecio_MenorAlCosto_QuedaInvalidoYNoCambiaElMarkup()
    {
        InicializarConUnItem(1000m);

        _sut.Items[0].PrecioVenta = 900m;

        _sut.Items[0].PrecioValido.Should().BeFalse();
        _sut.Items[0].PorcentajeGanancia.Should().Be(40m);
    }

    [Fact]
    public void EditarPrecio_DespuesDeUnoInvalido_ConUnValorValido_VuelveAEstarValido()
    {
        InicializarConUnItem(1000m);
        _sut.Items[0].PrecioVenta = 900m;

        _sut.Items[0].PrecioVenta = 1100m;

        _sut.Items[0].PrecioValido.Should().BeTrue();
        _sut.Items[0].PorcentajeGanancia.Should().Be(10m);
    }

    [Fact]
    public void EditarMarkup_Negativo_ConservaElPrecioAnterior()
    {
        InicializarConUnItem(1000m);

        _sut.Items[0].PorcentajeGanancia = -5m;

        _sut.Items[0].PrecioVenta.Should().Be(1400m);
    }

    [Fact]
    public void PrecioSoloLectura_ConCostoCero_EsVerdadero()
    {
        InicializarConUnItem(0m);

        _sut.Items[0].PrecioSoloLectura.Should().BeTrue();
        _sut.Items[0].PrecioValido.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObtenerDto_ConPrecioManual_LoEnviaComoPrecioVentaManual(bool sugerirClasificacion)
    {
        InicializarConUnItem(833m);
        _sut.SugerirClasificacion = sugerirClasificacion;
        _sut.Items[0].PrecioVenta = 1003m;

        var item = _sut.ObtenerDto().Items.Single();

        item.PrecioVentaManual.Should().Be(1003m);
        item.PorcentajeGanancia.Should().Be(Articulo.CalcularPorcentajeGanancia(833m, 1003m));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObtenerDto_SinPrecioManual_NoEnviaPrecioVentaManual(bool sugerirClasificacion)
    {
        InicializarConUnItem(1000m);
        _sut.SugerirClasificacion = sugerirClasificacion;
        _sut.Items[0].PorcentajeGanancia = 30m;

        var item = _sut.ObtenerDto().Items.Single();

        item.PrecioVentaManual.Should().BeNull();
        item.PorcentajeGanancia.Should().Be(30m);
    }

    [Fact]
    public void Inicializar_FilaNueva_StockInicialCeroYMinimoPorDefecto()
    {
        // Arrange
        var items = new List<CatalogoProveedorDto>
        {
            new() { Id = 5, IdProveedor = 1, CodigoProveedor = "C1", DescripcionProveedor = "Cuaderno", CostoReposicion = 800m }
        };

        // Act
        _sut.Inicializar(Array.Empty<CategoriaDto>(), Array.Empty<MarcaDto>(), items);

        // Assert
        _sut.Items[0].StockInicial.Should().Be(0);
        _sut.Items[0].StockMinimo.Should().Be(ItemIncorporacionArticuloDto.StockMinimoPorDefecto);
    }
}
