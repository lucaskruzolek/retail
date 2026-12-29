using FluentAssertions;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Articulos;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Proveedores;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class ArticuloFormViewModelTests
{
    private readonly ArticuloFormViewModel _sut = new();

    private readonly List<CategoriaDto> _categorias =
    [
        new() { IdCategoria = 1, NombreCategoria = "Escolar" },
        new() { IdCategoria = 2, NombreCategoria = "Comercial" }
    ];

    private readonly List<MarcaDto> _marcas =
    [
        new() { IdMarca = 1, NombreMarca = "Rivadavia" },
        new() { IdMarca = 2, NombreMarca = "Bic" }
    ];

    [Fact]
    public void RecalcularPrecioVenta_AlModificarCosto_ActualizaPrecioVentaCalculado()
    {
        // Arrange
        _sut.CostoReposicion = 1000m;
        _sut.PorcentajeGanancia = 50m;

        // Assert
        _sut.PrecioVentaCalculado.Should().Be(1500m);

        // Act - modificar costo reactivamente
        _sut.CostoReposicion = 2000m;

        // Assert
        _sut.PrecioVentaCalculado.Should().Be(3000m);
    }

    [Fact]
    public void RecalcularPrecioVenta_AlModificarPorcentajeGanancia_ActualizaPrecioVentaCalculado()
    {
        // Arrange
        _sut.CostoReposicion = 1000m;
        _sut.PorcentajeGanancia = 25m;

        // Assert
        _sut.PrecioVentaCalculado.Should().Be(1250m);

        // Act - modificar margen reactivamente
        _sut.PorcentajeGanancia = 40m;

        // Assert
        _sut.PrecioVentaCalculado.Should().Be(1400m);
    }

    [Fact]
    public void PrecioVentaIngresado_AlCambiarlo_RecalculaElCostoConElMargenFijo()
    {
        // Arrange
        _sut.CostoReposicion = 1000m;
        _sut.PorcentajeGanancia = 50m;

        // Act
        _sut.PrecioVentaIngresado = 3000m;

        // Assert
        _sut.CostoReposicion.Should().Be(2000m);
        _sut.PorcentajeGanancia.Should().Be(50m);
        _sut.PrecioVentaCalculado.Should().Be(3000m);
    }

    [Fact]
    public void PrecioVentaIngresado_FueraDeLaPolitica_QuedaTalCualYSeEnvia()
    {
        // Arrange
        _sut.RedondeoPrecio = RedondeoPrecioEnum.MultiploDe100Superior;
        _sut.PorcentajeGanancia = 40m;
        _sut.CostoReposicion = 50m;

        // Act
        _sut.PrecioVentaIngresado = 20m;

        // Assert
        _sut.PrecioVentaIngresado.Should().Be(20m);
        _sut.CostoReposicion.Should().Be(14.29m);
        _sut.ObtenerCrearDto().PrecioVenta.Should().Be(20m);
        _sut.ObtenerActualizarDto().PrecioVenta.Should().Be(20m);
    }

    [Fact]
    public void PrecioVentaIngresado_YLuegoOtroMargen_VuelveAlPrecioCalculado()
    {
        // Arrange
        _sut.RedondeoPrecio = RedondeoPrecioEnum.MultiploDe100Superior;
        _sut.PorcentajeGanancia = 40m;
        _sut.PrecioVentaIngresado = 20m;

        // Act
        _sut.PorcentajeGanancia = 50m;

        // Assert
        _sut.PrecioVentaIngresado.Should().Be(100m);
        _sut.ObtenerActualizarDto().PrecioVenta.Should().BeNull();
    }

    [Fact]
    public void PrecioVentaIngresado_ConFuentePrincipal_AjustaElMargenSinTocarElCosto()
    {
        // Arrange
        _sut.RedondeoPrecio = RedondeoPrecioEnum.MultiploDe100Superior;
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);

        // Act
        _sut.PrecioVentaIngresado = 1520m;

        // Assert
        _sut.CostoReposicion.Should().Be(1250m);
        _sut.PorcentajeGanancia.Should().Be(21.6m);
        _sut.PrecioVentaIngresado.Should().Be(1520m);
        _sut.ObtenerActualizarDto().PrecioVenta.Should().Be(1520m);
        _sut.Validar().Should().BeTrue();
    }

    [Fact]
    public void Validar_PrecioIngresadoMenorQueElCostoDeLaPrincipal_RetornaFalseYExplicaPorQue()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);
        _sut.PrecioVentaIngresado = 1000m;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeFalse();
        _sut.MensajeError.Should().Contain("menor que el costo");
    }

    [Fact]
    public void ConfigurarEdicion_ConPrecioGuardadoFueraDeLaPolitica_LoMuestraTalCual()
    {
        // Arrange
        _sut.RedondeoPrecio = RedondeoPrecioEnum.MultiploDe100Superior;
        var articulo = ArticuloConCosto(12m) with { PorcentajeGanancia = 66.6667m, PrecioVenta = 20m };

        // Act
        _sut.ConfigurarEdicion(articulo, [], _categorias, _marcas);

        // Assert
        _sut.PrecioVentaIngresado.Should().Be(20m);
    }

    [Fact]
    public void PrecioVentaIngresado_SinCambio_NoMueveElCosto()
    {
        // Arrange
        _sut.PorcentajeGanancia = 40m;
        _sut.CostoReposicion = 100.33m;

        // Act
        _sut.PrecioVentaIngresado = _sut.PrecioVentaCalculado;

        // Assert
        _sut.CostoReposicion.Should().Be(100.33m);
    }

    [Fact]
    public void EsServicio_IdaYVueltaAProducto_ConservaElStockSinMostrarUnAjuste()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);
        _sut.StockActual = 20;
        _sut.ConfirmarAjusteStock();

        // Act
        _sut.EsServicio = true;
        var manejaStockComoServicio = _sut.ManejaStockFisico;
        _sut.EsServicio = false;

        // Assert
        manejaStockComoServicio.Should().BeFalse();
        _sut.StockActual.Should().Be(20, "elegir Servicio y volver no debe perder el stock cargado");
    }

    [Fact]
    public void ObtenerActualizarDto_Servicio_EnviaStockEnCero()
    {
        // Arrange: el stock ya no se borra al elegir Servicio, así que el DTO es quien lo pone en cero
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);
        _sut.StockActual = 20;

        // Act
        _sut.EsServicio = true;
        var dto = _sut.ObtenerActualizarDto();

        // Assert
        dto.StockActual.Should().Be(0);
        dto.StockMinimo.Should().Be(0);
    }

    [Fact]
    public void RecalcularPrecioVenta_Servicio_MuestraElPrecioManualSinUsarCostoNiMargen()
    {
        // Arrange: el costo de una fotocopia no es calculable, así que el precio se carga directo
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.CostoReposicion = 1000m;
        _sut.PorcentajeGanancia = 50m;

        // Act
        _sut.EsServicio = true;
        _sut.PrecioManual = 120m;

        // Assert
        _sut.PrecioVentaCalculado.Should().Be(120m);
        _sut.CalculaPrecioDesdeCosto.Should().BeFalse();
    }

    [Fact]
    public void Validar_ServicioSinPrecioManual_RetornaFalseYExplicaPorQue()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Fotocopia simple";
        _sut.EsServicio = true;
        _sut.PrecioManual = 0m;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeFalse();
        _sut.MensajeError.Should().Contain("precio de venta");
    }

    [Fact]
    public void ObtenerCrearDto_Servicio_EnviaPrecioManualConCostoYMargenEnCero()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Fotocopia simple";
        _sut.CostoReposicion = 500m;
        _sut.PorcentajeGanancia = 40m;
        _sut.EsServicio = true;
        _sut.PrecioManual = 120m;

        // Act
        var dto = _sut.ObtenerCrearDto();

        // Assert
        dto.PrecioVenta.Should().Be(120m);
        dto.CostoReposicion.Should().Be(0m);
        dto.PorcentajeGanancia.Should().Be(0m);
    }

    [Fact]
    public void ObtenerActualizarDto_Producto_NoEnviaPrecioManual()
    {
        // Arrange: el precio de un producto lo calcula el dominio desde el costo
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);
        _sut.PrecioManual = 999m;

        // Act
        var dto = _sut.ObtenerActualizarDto();

        // Assert
        dto.PrecioVenta.Should().BeNull();
        dto.CostoReposicion.Should().Be(100m);
    }

    [Fact]
    public void ConfigurarEdicion_Servicio_CargaSuPrecioActualComoPrecioManual()
    {
        // Arrange
        var servicio = ArticuloConCosto(0m) with { EsServicio = true, PrecioVenta = 250m };

        // Act
        _sut.ConfigurarEdicion(servicio, [], _categorias, _marcas);

        // Assert
        _sut.PrecioManual.Should().Be(250m);
        _sut.PrecioVentaCalculado.Should().Be(250m);
    }

    [Fact]
    public void PuedeSerServicio_ConFuentes_EsFalsoYExplicaPorQue()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), DosFuentes(), _categorias, _marcas);

        // Assert
        _sut.PuedeSerServicio.Should().BeFalse();
        _sut.AvisoNoPuedeSerServicio.Should().Contain("Quite las fuentes");
    }

    [Fact]
    public void PuedeSerServicio_TrasQuitarTodasLasFuentes_EsVerdadero()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), DosFuentes(), _categorias, _marcas);

        // Act
        foreach (var fuente in _sut.Fuentes.ToList())
        {
            _sut.QuitarFuente(fuente);
        }

        // Assert
        _sut.PuedeSerServicio.Should().BeTrue();
        _sut.AvisoNoPuedeSerServicio.Should().BeNull();
    }

    [Fact]
    public void ConfigurarAlta_ConPorcentajePredeterminado_PrecargaElMarkupYCalculaElPrecio()
    {
        // Act
        _sut.ConfigurarAlta(_categorias, _marcas, porcentajeGananciaPredeterminado: 25m);
        _sut.CostoReposicion = 1000m;

        // Assert
        _sut.PorcentajeGanancia.Should().Be(25m);
        _sut.PrecioVentaCalculado.Should().Be(1250m);
    }

    [Fact]
    public void ConfigurarAlta_SinPorcentajePredeterminado_UsaElValorDeFabrica()
    {
        // Act
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.PorcentajeGanancia.Should().Be(40m);
    }

    [Fact]
    public void AgregarFuenteCommand_Servicio_NoSePuedeEjecutar()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Act
        _sut.EsServicio = true;

        // Assert
        _sut.AgregarFuenteCommand.CanExecute(null).Should().BeFalse();
        _sut.MostrarFuentes.Should().BeFalse("un servicio sin fuentes no muestra la sección");
    }

    [Fact]
    public void MostrarFuentes_ServicioConFuentesHeredadas_LaMuestraParaPoderQuitarlas()
    {
        // Arrange: un servicio con fuentes solo puede venir de datos anteriores a la regla
        var servicio = ArticuloConCosto(100m) with { EsServicio = true };

        // Act
        _sut.ConfigurarEdicion(servicio, DosFuentes(), _categorias, _marcas);

        // Assert
        _sut.MostrarFuentes.Should().BeTrue();
        _sut.AgregarFuenteCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Validar_DatosValidos_RetornaTrueYSinError()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Cuaderno 80 Hojas";
        _sut.IdCategoria = 1;
        _sut.IdMarca = 1;
        _sut.CostoReposicion = 500m;
        _sut.PorcentajeGanancia = 40m;
        _sut.StockActual = 15;
        _sut.StockMinimo = 5;
        _sut.EsServicio = false;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeTrue();
        _sut.TieneError.Should().BeFalse();
        _sut.MensajeError.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    public void Validar_DescripcionInvalida_RetornaFalseYError(string descInvalida)
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = descInvalida;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeFalse();
        _sut.TieneError.Should().BeTrue();
        _sut.MensajeError.Should().Contain("al menos 2 caracteres");
    }

    [Fact]
    public void Validar_CostoNegativo_RetornaFalseYError()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Artículo Válido";
        _sut.CostoReposicion = -10m;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeFalse();
        _sut.TieneError.Should().BeTrue();
        _sut.MensajeError.Should().Contain("costo de reposición no puede ser negativo");
    }

    [Fact]
    public void Validar_PorcentajeGananciaNegativo_RetornaFalseYError()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Artículo Válido";
        _sut.PorcentajeGanancia = -5m;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeFalse();
        _sut.TieneError.Should().BeTrue();
        _sut.MensajeError.Should().Contain("porcentaje de ganancia no puede ser negativo");
    }

    [Fact]
    public void ConfigurarEdicion_ConArticuloExistente_CargaDatosYRecalcula()
    {
        // Arrange
        var articulo = new ArticuloDto
        {
            IdArticulo = 42,
            CodigoBarras = "7791234567890",
            Descripcion = "Carpeta A4",
            IdCategoria = 2,
            IdMarca = 2,
            CostoReposicion = 800m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 1200m,
            StockActual = 12,
            StockMinimo = 3,
            EsServicio = false
        };

        // Act
        _sut.ConfigurarEdicion(articulo, [], _categorias, _marcas);

        // Assert
        _sut.EsModoEdicion.Should().BeTrue();
        _sut.IdArticulo.Should().Be(42);
        _sut.CodigoBarras.Should().Be("7791234567890");
        _sut.Descripcion.Should().Be("Carpeta A4");
        _sut.IdCategoria.Should().Be(2);
        _sut.IdMarca.Should().Be(2);
        _sut.CostoReposicion.Should().Be(800m);
        _sut.PorcentajeGanancia.Should().Be(50m);
        _sut.PrecioVentaCalculado.Should().Be(1200m);
        _sut.StockActual.Should().Be(12);
        _sut.StockMinimo.Should().Be(3);
    }

    [Fact]
    public void ObtenerCrearDto_RetornaDtoCorrectamente()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.CodigoBarras = " 7799999999999 ";
        _sut.Descripcion = " Goma de Borrar ";
        _sut.IdCategoria = 1;
        _sut.IdMarca = 1;
        _sut.CostoReposicion = 100m;
        _sut.PorcentajeGanancia = 60m;
        _sut.StockActual = 30;
        _sut.StockMinimo = 5;
        _sut.EsServicio = false;

        // Act
        var dto = _sut.ObtenerCrearDto();

        // Assert
        dto.CodigoBarras.Should().Be("7799999999999");
        dto.Descripcion.Should().Be("Goma de Borrar");
        dto.CostoReposicion.Should().Be(100m);
        dto.PorcentajeGanancia.Should().Be(60m);
        dto.StockActual.Should().Be(30);
    }

    [Fact]
    public void ConfigurarAlta_InicializaConNingunoPorDefecto()
    {
        // Act
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.Categorias.Should().HaveCount(3);
        _sut.Categorias[0].IdCategoria.Should().Be(0);
        _sut.Categorias[0].NombreCategoria.Should().Be("(Ninguna)");
        _sut.IdCategoria.Should().Be(0);

        _sut.Marcas.Should().HaveCount(3);
        _sut.Marcas[0].IdMarca.Should().Be(0);
        _sut.Marcas[0].NombreMarca.Should().Be("(Ninguno/a)");
        _sut.IdMarca.Should().Be(0);
    }

    [Fact]
    public void Validar_SinCategoriaNiMarca_RetornaTrueYSinError()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Servicio Especial";
        _sut.IdCategoria = 0;
        _sut.IdMarca = 0;
        _sut.EsServicio = true;
        _sut.PrecioManual = 100m;

        // Act
        var esValido = _sut.Validar();

        // Assert
        esValido.Should().BeTrue();
        _sut.TieneError.Should().BeFalse();
    }

    [Fact]
    public void ObtenerCrearDto_ConNingunaCategoriaNiMarca_RetornaDtoConValoresNulos()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Producto Sin Rubro Ni Marca";
        _sut.IdCategoria = 0;
        _sut.IdMarca = 0;

        // Act
        var dto = _sut.ObtenerCrearDto();

        // Assert
        dto.IdCategoria.Should().BeNull();
        dto.IdMarca.Should().BeNull();
    }

    // ---------- Sección Fuentes: estado deseado hasta Guardar (Track 4.3, A-19) ----------

    [Fact]
    public void ConfigurarEdicion_ConFuentes_LasOrdenaPorCostoConLaPrincipalYMuestraSuCosto()
    {
        // Arrange: el costo guardado (1300) difiere del de la principal (1250); el guardado fijará el de la principal
        var articulo = ArticuloConCosto(1300m);
        IReadOnlyList<FuenteArticuloDto> fuentes =
        [
            Fuente(25, "Distribuidora Sur", 1250m, esPrincipal: true),
            Fuente(26, "Mayorista Norte", 1100m)
        ];

        // Act
        _sut.ConfigurarEdicion(articulo, fuentes, _categorias, _marcas);

        // Assert
        _sut.Fuentes.Select(f => f.IdCatalogoProveedor).Should().Equal(26, 25);
        _sut.IdCatalogoProveedor.Should().Be(25);
        _sut.TieneFuentes.Should().BeTrue();
        _sut.Fuentes.Should().HaveCount(2);
        _sut.CostoReposicion.Should().Be(1250m);
    }

    [Fact]
    public void CostoEditable_ConPrincipal_EsSoloLecturaYNombraAlProveedor()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);

        // Assert
        _sut.TieneFuentePrincipal.Should().BeTrue();
        _sut.CostoSoloLectura.Should().BeTrue();
        _sut.CostoEditable.Should().BeFalse();
        _sut.TextoOrigenCosto.Should().Be("Fijado por la fuente principal: Distribuidora Sur");
    }

    [Fact]
    public void CostoEditable_SinFuentes_EsEditableYSinTextoDeOrigen()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.CostoEditable.Should().BeTrue();
        _sut.CostoSoloLectura.Should().BeFalse();
        _sut.TextoOrigenCosto.Should().BeEmpty();
    }

    [Fact]
    public void CostoEditable_TrasQuitarLaPrincipal_VuelveAEditarseYConservaElCosto()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);
        var cambios = new List<string?>();
        _sut.PropertyChanged += (_, e) => cambios.Add(e.PropertyName);

        // Act
        _sut.QuitarFuenteCommand.Execute(_sut.Fuentes.Single(f => f.IdCatalogoProveedor == 25));

        // Assert
        _sut.CostoEditable.Should().BeTrue();
        _sut.CostoReposicion.Should().Be(1250m);
        _sut.TextoOrigenCosto.Should().BeEmpty();
        cambios.Should().Contain([nameof(ArticuloFormViewModel.CostoEditable), nameof(ArticuloFormViewModel.CostoSoloLectura)]);
    }

    [Fact]
    public void StockActual_EnAlta_EsEditableYSeLlamaStockInicial()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.StockActualEditable.Should().BeTrue();
        _sut.MostrarStockSoloLectura.Should().BeFalse();
        _sut.EtiquetaStockActual.Should().Be("Stock inicial");
    }

    [Fact]
    public void StockActual_EnEdicion_NoEsEditableHastaAjustarStock()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);

        // Assert (antes)
        _sut.StockActualEditable.Should().BeFalse();
        _sut.MostrarStockSoloLectura.Should().BeTrue();
        _sut.EtiquetaStockActual.Should().Be("Stock actual");

        // Act
        _sut.AjustarStockCommand.Execute(null);

        // Assert (después)
        _sut.StockActualEditable.Should().BeTrue();
        _sut.MostrarStockSoloLectura.Should().BeFalse();
        _sut.MostrarAccionesAjusteStock.Should().BeTrue();
    }

    [Fact]
    public void DescartarAjusteStock_RestauraElValorOriginal()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);
        _sut.AjustarStockCommand.Execute(null);
        _sut.StockActual = 25;

        // Act
        _sut.DescartarAjusteStockCommand.Execute(null);

        // Assert
        _sut.StockActual.Should().Be(10);
        _sut.EstaAjustandoStock.Should().BeFalse();
        _sut.TieneAjusteStock.Should().BeFalse();
    }

    [Fact]
    public void ConfirmarAjusteStock_ConservaElValorYMuestraLaDiferencia()
    {
        // Arrange
        var articulo = new ArticuloDto
        {
            IdArticulo = 10,
            Descripcion = "Cuaderno Espiral A4",
            CostoReposicion = 100m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 140m,
            StockActual = 0,
            StockMinimo = 2,
            EsServicio = false
        };
        _sut.ConfigurarEdicion(articulo, [], _categorias, _marcas);
        _sut.AjustarStockCommand.Execute(null);
        _sut.StockActual = 12;

        // Act
        _sut.ConfirmarAjusteStockCommand.Execute(null);

        // Assert
        _sut.StockActual.Should().Be(12);
        _sut.EstaAjustandoStock.Should().BeFalse();
        _sut.TieneAjusteStock.Should().BeTrue();
        _sut.TextoAjusteStock.Should().Be("Ajuste: 0 → 12 (+12)");
    }

    [Fact]
    public void ConfigurarEdicion_FechaDeLista_SeMuestraEnHoraLocalYMarcaLaListaVieja()
    {
        // Arrange: el reloj está en UTC-3 el 29/10/2026; una lista de 01:00 UTC es del 28/10 local
        var sut = new ArticuloFormViewModel(new RelojDePrueba(new DateTimeOffset(2026, 10, 29, 15, 0, 0, TimeSpan.Zero)));
        IReadOnlyList<FuenteArticuloDto> fuentes =
        [
            Fuente(25, "Distribuidora Sur", 100m, esPrincipal: true, fechaUtc: new DateTime(2026, 10, 29, 1, 0, 0)),
            Fuente(26, "Mayorista Norte", 200m, fechaUtc: new DateTime(2026, 9, 20, 12, 0, 0))
        ];

        // Act
        sut.ConfigurarEdicion(ArticuloConCosto(100m), fuentes, _categorias, _marcas);

        // Assert
        sut.Fuentes[0].FechaLocal.Date.Should().Be(new DateTime(2026, 10, 28));
        sut.Fuentes[0].ListaDesactualizada.Should().BeFalse();
        sut.Fuentes[1].ListaDesactualizada.Should().BeTrue("tiene 39 días y el umbral es 30");
    }

    [Fact]
    public async Task AgregarFuenteAsync_SinPrincipal_LaPrimeraQuedaPrincipalTomaSuCostoYCompletaElAlta()
    {
        // Arrange (M1)
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.PorcentajeGanancia = 50m;
        _sut.OnAbrirSelectorProveedorAsync = (termino, ids) => Task.FromResult<CatalogoProveedorDto?>(Item(55, 1000m));

        // Act
        await _sut.AgregarFuenteCommand.ExecuteAsync(null);

        // Assert
        _sut.Fuentes.Should().ContainSingle().Which.EsPrincipal.Should().BeTrue();
        _sut.IdCatalogoProveedor.Should().Be(55);
        _sut.CostoReposicion.Should().Be(1000m);
        _sut.PrecioVentaCalculado.Should().Be(1500m);
        _sut.Descripcion.Should().Be("Cuaderno A4 80H Rayado");
        _sut.CodigoBarras.Should().Be("7798888888888");
    }

    [Fact]
    public async Task AgregarFuenteAsync_ConPrincipal_LaUbicaPorCostoSinCambiarLaPrincipalNiElCosto()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), [Fuente(25, "Distribuidora Sur", 1250m, esPrincipal: true)], _categorias, _marcas);
        _sut.OnAbrirSelectorProveedorAsync = (termino, ids) => Task.FromResult<CatalogoProveedorDto?>(Item(55, 1000m));

        // Act
        await _sut.AgregarFuenteCommand.ExecuteAsync(null);

        // Assert
        _sut.Fuentes.Select(f => f.IdCatalogoProveedor).Should().Equal(55, 25);
        _sut.IdCatalogoProveedor.Should().Be(25);
        _sut.CostoReposicion.Should().Be(1250m);
        _sut.Fuentes.Should().HaveCount(2);
    }

    [Fact]
    public async Task AgregarFuenteAsync_InformaAlSelectorLasFuentesDelFormularioEIgnoraUnaRepetida()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), [Fuente(25, "Distribuidora Sur", 1250m, esPrincipal: true)], _categorias, _marcas);
        IReadOnlyCollection<int>? idsInformados = null;
        string? terminoInformado = null;
        _sut.OnAbrirSelectorProveedorAsync = (termino, ids) =>
        {
            terminoInformado = termino;
            idsInformados = ids;
            return Task.FromResult<CatalogoProveedorDto?>(Item(25, 1250m));
        };

        // Act
        await _sut.AgregarFuenteCommand.ExecuteAsync(null);

        // Assert
        terminoInformado.Should().Be("Cuaderno Espiral A4");
        idsInformados.Should().Equal(25);
        _sut.Fuentes.Should().ContainSingle();
    }

    [Fact]
    public async Task AgregarFuenteAsync_SeleccionCancelada_NoCambiaNada()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.CostoReposicion = 600m;
        _sut.OnAbrirSelectorProveedorAsync = (termino, ids) => Task.FromResult<CatalogoProveedorDto?>(null);

        // Act
        await _sut.AgregarFuenteCommand.ExecuteAsync(null);

        // Assert
        _sut.NoTieneFuentes.Should().BeTrue();
        _sut.IdCatalogoProveedor.Should().BeNull();
        _sut.CostoReposicion.Should().Be(600m);
    }

    [Fact]
    public void MarcarPrincipal_OtraFuente_LaVuelvePrincipalYMuestraSuCosto()
    {
        // Arrange (M2)
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);
        _sut.PorcentajeGanancia = 50m;
        var norte = _sut.Fuentes.Single(f => f.IdCatalogoProveedor == 26);

        // Act
        _sut.MarcarPrincipalCommand.Execute(norte);

        // Assert
        _sut.IdCatalogoProveedor.Should().Be(26);
        _sut.Fuentes.Count(f => f.EsPrincipal).Should().Be(1);
        _sut.CostoReposicion.Should().Be(1100m);
        _sut.PrecioVentaCalculado.Should().Be(1650m);
    }

    [Fact]
    public void QuitarFuente_LaPrincipal_QuedaSinPrincipalYConservaElCosto()
    {
        // Arrange (M3)
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);
        var sur = _sut.Fuentes.Single(f => f.IdCatalogoProveedor == 25);

        // Act
        _sut.QuitarFuenteCommand.Execute(sur);

        // Assert
        _sut.Fuentes.Select(f => f.IdCatalogoProveedor).Should().Equal(26);
        _sut.IdCatalogoProveedor.Should().BeNull();
        _sut.CostoReposicion.Should().Be(1250m);
        _sut.Fuentes.Should().HaveCount(1);
    }

    [Fact]
    public void ObtenerActualizarDto_ConFuentes_EnviaElEstadoDeseadoConLaPrincipal()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);

        // Act
        var dto = _sut.ObtenerActualizarDto();

        // Assert
        dto.IdsFuentes.Should().BeEquivalentTo([25, 26]);
        dto.IdCatalogoProveedor.Should().Be(25);
    }

    [Fact]
    public void ObtenerCrearDto_SinFuentes_EnviaListaVaciaYSinPrincipal()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Producto artesanal";

        // Act
        var dto = _sut.ObtenerCrearDto();

        // Assert
        dto.IdsFuentes.Should().BeEmpty();
        dto.IdCatalogoProveedor.Should().BeNull();
    }

    [Fact]
    public void ConfigurarAlta_DespuesDeEditarConFuentes_LasDescarta()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(1250m), DosFuentes(), _categorias, _marcas);

        // Act
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.NoTieneFuentes.Should().BeTrue();
        _sut.IdCatalogoProveedor.Should().BeNull();
    }

    private static ArticuloDto ArticuloConCosto(decimal costo)
    {
        return new ArticuloDto
        {
            IdArticulo = 10,
            Descripcion = "Cuaderno Espiral A4",
            CostoReposicion = costo,
            PorcentajeGanancia = 40m,
            PrecioVenta = costo * 1.4m,
            StockActual = 10,
            StockMinimo = 2,
            EsServicio = false
        };
    }

    /// <summary>Sur (25, costo 1250) es la principal; Norte (26, costo 1100) es adicional.</summary>
    private static IReadOnlyList<FuenteArticuloDto> DosFuentes()
    {
        return
        [
            Fuente(25, "Distribuidora Sur", 1250m, esPrincipal: true),
            Fuente(26, "Mayorista Norte", 1100m)
        ];
    }

    private static FuenteArticuloDto Fuente(int id, string proveedor, decimal costo, bool esPrincipal = false, DateTime? fechaUtc = null)
    {
        return new FuenteArticuloDto
        {
            IdCatalogoProveedor = id,
            IdProveedor = id,
            RazonSocialProveedor = proveedor,
            CodigoProveedor = $"COD-{id}",
            Descripcion = "Cuaderno Espiral 80H A4",
            CostoActual = costo,
            FechaActualizacion = fechaUtc ?? DateTime.UtcNow,
            EsPrincipal = esPrincipal
        };
    }

    private static CatalogoProveedorDto Item(int id, decimal costo)
    {
        return new CatalogoProveedorDto
        {
            Id = id,
            IdProveedor = 3,
            ProveedorRazonSocial = "Distribuidora Papelera",
            CodigoProveedor = "PAP-001",
            DescripcionProveedor = "Cuaderno A4 80H Rayado",
            CodigoBarras = "7798888888888",
            CostoReposicion = costo,
            FechaActualizacion = DateTime.UtcNow
        };
    }

    // ---------- Edición de una presentación derivada (RF-21) ----------

    [Fact]
    public void ConfigurarEdicion_PresentacionDerivada_ActivaModoDerivadoConAvisoDeCosto()
    {
        // Act
        _sut.ConfigurarEdicion(PresentacionDerivada(), [], _categorias, _marcas);

        // Assert
        _sut.EsDerivado.Should().BeTrue();
        _sut.NoEsDerivado.Should().BeFalse();
        _sut.UnidadesPorOrigen.Should().Be(100);
        _sut.TituloVentana.Should().Be("Modificar Presentación de Venta");
        _sut.AvisoCostoDerivado.Should().Contain("÷ 100").And.Contain("se reemplazará");
    }

    [Fact]
    public void ConfigurarEdicion_ArticuloComun_NoMuestraAvisoDeCosto()
    {
        // Arrange
        var articulo = PresentacionDerivada() with { IdArticuloOrigen = null, UnidadesPorOrigen = null };

        // Act
        _sut.ConfigurarEdicion(articulo, [], _categorias, _marcas);

        // Assert
        _sut.EsDerivado.Should().BeFalse();
        _sut.AvisoCostoDerivado.Should().BeEmpty();
        _sut.TituloVentana.Should().Be("Modificar Artículo de Catálogo");
    }

    [Fact]
    public void ConfigurarAlta_DespuesDeEditarUnaPresentacion_SaleDelModoDerivado()
    {
        // Arrange
        _sut.ConfigurarEdicion(PresentacionDerivada(), [], _categorias, _marcas);

        // Act
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.EsDerivado.Should().BeFalse();
        _sut.UnidadesPorOrigen.Should().BeNull();
    }

    [Fact]
    public void ObtenerActualizarDto_PresentacionConCostoEditado_EnviaElCostoManualSinCatalogoNiServicio()
    {
        // Arrange: la regla 4 permite editar el costo de un derivado
        _sut.ConfigurarEdicion(PresentacionDerivada(), [], _categorias, _marcas);
        _sut.CostoReposicion = 12.5m;

        // Act
        var dto = _sut.ObtenerActualizarDto();

        // Assert
        dto.CostoReposicion.Should().Be(12.5m);
        dto.IdCatalogoProveedor.Should().BeNull();
        dto.EsServicio.Should().BeFalse();
    }

    [Fact]
    public void ConfigurarAlta_PorDefecto_ElIvaEs21PorCiento()
    {
        // Act
        _sut.ConfigurarAlta(_categorias, _marcas);

        // Assert
        _sut.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado21);
        _sut.OpcionesTratamientoIva.Select(o => o.Valor).Should().Equal(
            TratamientoIvaEnum.Gravado21,
            TratamientoIvaEnum.Gravado10_5,
            TratamientoIvaEnum.Exento);
    }

    [Fact]
    public void ObtenerCrearDto_ConIvaExento_EnviaElTratamiento()
    {
        // Arrange
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Libro de cuentos";
        _sut.TratamientoIva = TratamientoIvaEnum.Exento;

        // Act
        var dto = _sut.ObtenerCrearDto();

        // Assert
        dto.TratamientoIva.Should().Be(TratamientoIvaEnum.Exento);
        _sut.TratamientoIvaACambiar.Should().BeNull("en el alta el IVA viaja en el DTO de creación");
    }

    [Fact]
    public void TratamientoIvaACambiar_EdicionSinCambio_EsNulo()
    {
        // Arrange
        var articulo = new ArticuloDto
        {
            IdArticulo = 10,
            Descripcion = "Cuaderno Espiral A4",
            CostoReposicion = 100m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 140m,
            StockActual = 0,
            StockMinimo = 0,
            EsServicio = false,
            TratamientoIva = TratamientoIvaEnum.Gravado10_5
        };

        // Act
        _sut.ConfigurarEdicion(articulo, [], _categorias, _marcas);

        // Assert
        _sut.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado10_5);
        _sut.TratamientoIvaACambiar.Should().BeNull();
    }

    [Fact]
    public void TratamientoIvaACambiar_EdicionConCambio_DevuelveElNuevoTratamiento()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);

        // Act
        _sut.TratamientoIva = TratamientoIvaEnum.Exento;

        // Assert
        _sut.TratamientoIvaACambiar.Should().Be(TratamientoIvaEnum.Exento);
    }

    [Fact]
    public void ConfirmarTratamientoIvaAplicado_DespuesDelCambio_NoVuelveAPedirloEnUnReintento()
    {
        // Arrange
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);
        _sut.TratamientoIva = TratamientoIvaEnum.Gravado10_5;

        // Act
        _sut.ConfirmarTratamientoIvaAplicado();

        // Assert
        _sut.TratamientoIvaACambiar.Should().BeNull();
    }

    [Fact]
    public void TratamientoIvaEditable_PresentacionDerivada_EstaDeshabilitadoYMuestraElDelOrigen()
    {
        // Arrange
        var derivada = new ArticuloDto
        {
            IdArticulo = 8,
            Descripcion = "Libro (unidad)",
            IdArticuloOrigen = 7,
            UnidadesPorOrigen = 10,
            CostoReposicion = 100m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 140m,
            StockActual = 0,
            StockMinimo = 0,
            EsServicio = false,
            TratamientoIva = TratamientoIvaEnum.Exento
        };

        // Act
        _sut.ConfigurarEdicion(derivada, [], _categorias, _marcas);

        // Assert
        _sut.TratamientoIvaEditable.Should().BeFalse();
        _sut.TratamientoIva.Should().Be(TratamientoIvaEnum.Exento);
        _sut.NotaIvaDerivado.Should().Be("Lo hereda del artículo de origen.");
        _sut.TratamientoIvaACambiar.Should().BeNull();
    }

    [Fact]
    public void TratamientoIvaEditable_ArticuloDeCompra_EstaHabilitadoYSinNota()
    {
        // Act
        _sut.ConfigurarEdicion(ArticuloConCosto(100m), [], _categorias, _marcas);

        // Assert
        _sut.TratamientoIvaEditable.Should().BeTrue();
        _sut.NotaIvaDerivado.Should().BeNull();
    }

    private static ArticuloDto PresentacionDerivada()
    {
        return new ArticuloDto
        {
            IdArticulo = 8,
            Descripcion = "Sobre manila (unidad)",
            IdArticuloOrigen = 7,
            UnidadesPorOrigen = 100,
            CostoReposicion = 10m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 15m,
            StockActual = 20,
            StockMinimo = 5,
            EsServicio = false
        };
    }

    [Fact]
    public void AgregarCodigo_SinPrincipalYLuegoOtro_CompletaElPrincipalYSumaElAdicional()
    {
        _sut.ConfigurarAlta(_categorias, _marcas);

        _sut.CodigoNuevo = "111";
        _sut.AgregarCodigo();
        _sut.CodigoNuevo = "222";
        _sut.AgregarCodigo();

        _sut.CodigoBarras.Should().Be("111");
        _sut.ObtenerCrearDto().CodigosAdicionales.Should().Equal("222");
        _sut.CodigoNuevo.Should().BeEmpty();
    }

    [Fact]
    public void Validar_ConCodigoEscritoSinAgregar_LoIncluye()
    {
        _sut.ConfigurarAlta(_categorias, _marcas);
        _sut.Descripcion = "Lapicera";
        _sut.CodigoBarras = "111";
        _sut.CodigoNuevo = "222";

        _sut.Validar().Should().BeTrue();

        _sut.CodigosAdicionales.Should().Equal("222");
    }
}
