using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class ArticuloTests
{
    [Theory]
    [InlineData(100.0, 50.0, 150.0)]
    [InlineData(2500.50, 30.0, 3251.0)] // 3250,65 se redondea al peso entero más cercano (D-38)
    [InlineData(1000.0, 0.0, 1000.0)]
    public void CalcularPrecioVenta_ValoresValidos_DebeCalcularPrecioCorrectamente(
        decimal costo,
        decimal porcentajeGanancia,
        decimal precioEsperado)
    {
        // Act
        var resultado = Articulo.CalcularPrecioVenta(costo, porcentajeGanancia, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        resultado.Should().Be(precioEsperado);
    }

    [Fact]
    public void CalcularPrecioVenta_ConPoliticaMultiploDe10Superior_RedondeaAlMultiploSuperior()
    {
        // Act: 1000 × 1,35 = 1350 (ya es múltiplo) y 1234 × 1,35 = 1665,90 (sube al siguiente múltiplo de 10)
        var exacto = Articulo.CalcularPrecioVenta(1000m, 35m, RedondeoPrecioEnum.MultiploDe10Superior);
        var conResto = Articulo.CalcularPrecioVenta(1234m, 35m, RedondeoPrecioEnum.MultiploDe10Superior);

        // Assert
        exacto.Should().Be(1350m);
        conResto.Should().Be(1670m);
    }

    [Fact]
    public void CalcularPrecioVenta_InferiorBajoElCosto_NoVendeAPerdida()
    {
        // Act: 40,30 × 1,0025 = 40,40: el múltiplo inferior de 100 (0) quedaría bajo el costo, así que sube a 100
        var resultado = Articulo.CalcularPrecioVenta(40.30m, 0.25m, RedondeoPrecioEnum.MultiploDe100Inferior);

        // Assert
        resultado.Should().Be(100m);
    }

    [Fact]
    public void ActualizarCostoYRecalcularPrecio_ConPolitica_UsaLaPoliticaRecibida()
    {
        // Arrange: costo 1000 con 35 % de ganancia
        var articulo = new Articulo { CostoReposicion = 1000m, PorcentajeGanancia = 35m };

        // Act: 1234 × 1,35 = 1665,90
        articulo.ActualizarCostoYRecalcularPrecio(1234m, RedondeoPrecioEnum.MultiploDe10Superior);

        // Assert
        articulo.CostoReposicion.Should().Be(1234m);
        articulo.PrecioVenta.Should().Be(1670m);
    }

    [Fact]
    public void CalcularPrecioVenta_CostoNegativo_DebeLanzarArgumentOutOfRangeException()
    {
        // Act
        var act = () => Articulo.CalcularPrecioVenta(-10m, 30m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("*costo de reposición*");
    }

    [Fact]
    public void CalcularPrecioVenta_PorcentajeGananciaNegativo_DebeLanzarArgumentOutOfRangeException()
    {
        // Act
        var act = () => Articulo.CalcularPrecioVenta(100m, -5m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("*porcentaje de ganancia*");
    }

    [Fact]
    public void ActualizarCostoYRecalcularPrecio_DebeActualizarCostoYPrecioVenta()
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Cuaderno Rivadavia 100H",
            CostoReposicion = 1000m,
            PorcentajeGanancia = 40m,
            PrecioVenta = 1400m
        };

        // Act
        articulo.ActualizarCostoYRecalcularPrecio(1500m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        articulo.CostoReposicion.Should().Be(1500m);
        articulo.PrecioVenta.Should().Be(2100m);
    }

    [Theory]
    [InlineData(2, 5, true)]
    [InlineData(5, 5, true)]
    [InlineData(6, 5, false)]
    public void TieneStockBajo_ArticuloFisico_DebeEvaluarSegunStockMinimo(
        int stockActual,
        int stockMinimo,
        bool esperadoCritico)
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Regla 30cm",
            EsServicio = false,
            StockActual = stockActual,
            StockMinimo = stockMinimo
        };

        // Assert
        articulo.TieneStockBajo.Should().Be(esperadoCritico);
    }

    [Fact]
    public void CambiarAvisoStockBajo_Desactivado_DejaDeIndicarCriticoYSigueContandoStock()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Sobres (pack x100)", StockActual = 1, StockMinimo = 5 };

        // Act
        articulo.CambiarAvisoStockBajo(false);
        articulo.DescontarStock(1);

        // Assert
        articulo.TieneStockBajo.Should().BeFalse();
        articulo.StockActual.Should().Be(0);

        articulo.CambiarAvisoStockBajo(true);
        articulo.TieneStockBajo.Should().BeTrue();
    }

    [Fact]
    public void TieneStockBajo_EsServicio_NuncaDebeIndicarCritico()
    {
        // Arrange
        var servicio = new Articulo
        {
            Descripcion = "Servicio de Plastificado A4",
            EsServicio = true,
            StockActual = 0,
            StockMinimo = 0
        };

        // Assert
        servicio.TieneStockBajo.Should().BeFalse();
    }

    [Fact]
    public void ActualizarDatos_ValoresValidos_DebeActualizarCamposCorrectamente()
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Original",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m,
            StockActual = 10,
            StockMinimo = 2,
            EsServicio = false
        };
        articulo.Clasificar(1, OrigenClasificacionEnum.Manual, 1, OrigenClasificacionEnum.Manual);

        // Act
        articulo.ActualizarDatos(
            descripcion: "Modificado",
            idCategoria: 2,
            idMarca: 3,
            codigoBarras: "7791234567890",
            costoReposicion: 200m,
            porcentajeGanancia: 25m,
            stockActual: 15,
            stockMinimo: 5,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        articulo.Descripcion.Should().Be("Modificado");
        articulo.IdCategoria.Should().Be(2);
        articulo.IdMarca.Should().Be(3);
        articulo.CodigoBarras.Should().Be("7791234567890");
        articulo.CostoReposicion.Should().Be(200m);
        articulo.PorcentajeGanancia.Should().Be(25m);
        articulo.PrecioVenta.Should().Be(250m);
        articulo.StockActual.Should().Be(15);
        articulo.StockMinimo.Should().Be(5);
    }

    [Fact]
    public void ActualizarDatos_ArticuloArtesanal_PermiteCodigoBarrasNulo()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Original" };

        // Act
        articulo.ActualizarDatos(
            descripcion: "Cuenco Artesanal de Barro",
            idCategoria: 1,
            idMarca: 1,
            codigoBarras: null,
            costoReposicion: 500m,
            porcentajeGanancia: 60m,
            stockActual: 4,
            stockMinimo: 1,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        articulo.CodigoBarras.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ActualizarDatos_DescripcionInvalida_DebeLanzarArgumentException(string descripcionInvalida)
    {
        // Arrange
        var articulo = new Articulo();

        // Act
        var act = () => articulo.ActualizarDatos(
            descripcion: descripcionInvalida,
            idCategoria: 1,
            idMarca: 1,
            codigoBarras: null,
            costoReposicion: 100m,
            porcentajeGanancia: 50m,
            stockActual: 10,
            stockMinimo: 2,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ActualizarDatos_CategoriaYMarcaNulas_DebePermitirValoresNulos()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Original" };

        // Act
        articulo.ActualizarDatos(
            descripcion: "Artículo Sin Rubro Ni Marca",
            idCategoria: null,
            idMarca: null,
            codigoBarras: null,
            costoReposicion: 100m,
            porcentajeGanancia: 50m,
            stockActual: 5,
            stockMinimo: 1,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        articulo.IdCategoria.Should().BeNull();
        articulo.IdMarca.Should().BeNull();
    }

    [Fact]
    public void QuitarFuentePrincipal_ArticuloConPrincipal_QuedaSinPrincipalYConservaElCosto()
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Resma A4",
            CostoReposicion = 5000m,
            PorcentajeGanancia = 30m,
            PrecioVenta = 6500m
        };
        var fuente = CrearFuente(id: 15, costo: 5000m);
        fuente.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        // Act
        articulo.QuitarFuentePrincipal();

        // Assert
        articulo.IdCatalogoProveedor.Should().BeNull();
        articulo.CostoReposicion.Should().Be(5000m); // Preserva el último costo
        articulo.PrecioVenta.Should().Be(6500m);
    }

    // ---------- Fuentes múltiples y fuente principal (Track 4.3, A-16, J1) ----------

    [Fact]
    public void MarcarFuentePrincipal_FuenteDelArticulo_LaHacePrincipalYTomaSuCosto()
    {
        var articulo = CrearArticuloConFuentes(id: 7);
        var fuente = CrearFuente(id: 42, costo: 1200m);
        fuente.AsignarArticulo(articulo);

        articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        articulo.IdCatalogoProveedor.Should().Be(42);
        articulo.CostoReposicion.Should().Be(1200m);
        articulo.PrecioVenta.Should().Be(1800m); // 1200 + 50%
    }

    [Fact]
    public void MarcarFuentePrincipal_ArticuloNuevoSinId_ReconoceLaFuentePorLaInstancia()
    {
        var articulo = CrearArticuloConFuentes(id: 0);
        var fuente = CrearFuente(id: 42, costo: 1200m);
        fuente.AsignarArticulo(articulo);

        articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        articulo.IdCatalogoProveedor.Should().Be(42);
    }

    [Fact]
    public void MarcarFuentePrincipal_CambioDePrincipal_LaAnteriorSigueSiendoFuente()
    {
        var articulo = CrearArticuloConFuentes(id: 7);
        var anterior = CrearFuente(id: 42, costo: 1200m);
        var nueva = CrearFuente(id: 43, costo: 1100m);
        anterior.AsignarArticulo(articulo);
        nueva.AsignarArticulo(articulo);
        articulo.MarcarFuentePrincipal(anterior, RedondeoPrecioEnum.EnteroMasCercano);

        articulo.MarcarFuentePrincipal(nueva, RedondeoPrecioEnum.EnteroMasCercano);

        articulo.IdCatalogoProveedor.Should().Be(43);
        articulo.CostoReposicion.Should().Be(1100m);
        anterior.EsFuenteDe(articulo).Should().BeTrue();
    }

    [Fact]
    public void MarcarFuentePrincipal_ItemQueNoEsFuente_LanzaDomainExceptionSinModificarElArticulo()
    {
        var articulo = CrearArticuloConFuentes(id: 7);
        var ajena = CrearFuente(id: 42, costo: 1200m);

        var act = () => articulo.MarcarFuentePrincipal(ajena, RedondeoPrecioEnum.EnteroMasCercano);

        act.Should().Throw<DomainException>().WithMessage("*no es fuente de este artículo*");
        articulo.IdCatalogoProveedor.Should().BeNull();
        articulo.CostoReposicion.Should().Be(1000m);
    }

    [Fact]
    public void MarcarFuentePrincipal_Servicio_LanzaDomainExceptionSinModificarElCosto()
    {
        // Un servicio con un ítem ya vinculado solo puede venir de datos anteriores a la regla: igual no toma principal
        var servicio = CrearArticuloConFuentes(id: 7);
        var fuente = CrearFuente(id: 42, costo: 1200m);
        fuente.AsignarArticulo(servicio);
        servicio.EsServicio = true;

        var act = () => servicio.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        act.Should().Throw<DomainException>().WithMessage("*no puede tener fuente principal*");
        servicio.IdCatalogoProveedor.Should().BeNull();
        servicio.CostoReposicion.Should().Be(1000m);
    }

    [Fact]
    public void MarcarFuentePrincipal_ItemFuenteDeOtroArticulo_LanzaDomainException()
    {
        var articulo = CrearArticuloConFuentes(id: 7);
        var fuente = CrearFuente(id: 42, costo: 1200m);
        fuente.AsignarArticulo(CrearArticuloConFuentes(id: 8));

        var act = () => articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        act.Should().Throw<DomainException>();
        articulo.IdCatalogoProveedor.Should().BeNull();
    }

    [Fact]
    public void MarcarFuentePrincipal_ItemSinGuardar_LanzaArgumentOutOfRangeException()
    {
        var articulo = CrearArticuloConFuentes(id: 7);
        var fuente = CrearFuente(id: 0, costo: 1200m);
        fuente.AsignarArticulo(articulo);

        var act = () => articulo.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void MarcarFuentePrincipal_FuenteNula_LanzaArgumentNullException()
    {
        var articulo = CrearArticuloConFuentes(id: 7);

        var act = () => articulo.MarcarFuentePrincipal(null!, RedondeoPrecioEnum.EnteroMasCercano);

        act.Should().Throw<ArgumentNullException>();
    }

    // ---------- Redondeo (D-06) ----------

    [Fact]
    public void CalcularPrecioVenta_PuntoMedio_RedondeaAlejandoseDeCero()
    {
        // Act: 3 × 1,5 = 4,5 (con ToEven daría 4)
        var resultado = Articulo.CalcularPrecioVenta(3m, 50m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        resultado.Should().Be(5m);
    }

    // ---------- Markup derivado del precio (el redondeo global es solo de precios, D-38) ----------

    [Theory]
    [InlineData(1000, 1250, 25)]
    [InlineData(200, 300, 50)]
    [InlineData(100, 100, 0)]
    public void CalcularPorcentajeGanancia_PrecioMayorOIgualAlCosto_DevuelveElMarkupExacto(
        decimal costo,
        decimal precio,
        decimal porcentajeEsperado)
    {
        var resultado = Articulo.CalcularPorcentajeGanancia(costo, precio);

        resultado.Should().Be(porcentajeEsperado);
    }

    [Theory]
    [InlineData(1500, 50, RedondeoPrecioEnum.EnteroMasCercano)]
    [InlineData(1000, 50, RedondeoPrecioEnum.MultiploDe50Superior)]
    [InlineData(1000, 35, RedondeoPrecioEnum.MultiploDe50Inferior)]
    [InlineData(999, 250, RedondeoPrecioEnum.EnteroMasCercano)]
    public void CalcularCostoDesdePrecio_PrecioAdmitidoPorElRedondeo_ElCostoVuelveADarEsePrecio(
        int precio,
        int porcentaje,
        RedondeoPrecioEnum redondeo)
    {
        var costo = Articulo.CalcularCostoDesdePrecio(precio, porcentaje, redondeo);

        Articulo.CalcularPrecioVenta(costo, porcentaje, redondeo).Should().Be(precio);
    }

    [Fact]
    public void CalcularPorcentajeGanancia_PrecioQueNoDaMarkupRedondo_NoRedondeaElMarkup()
    {
        // 1000 / 833 - 1 = 20,0480...%: el markup conserva sus decimales, no se recorta a 20,05.
        var resultado = Articulo.CalcularPorcentajeGanancia(833m, 1000m);

        resultado.Should().BeInRange(20.048m, 20.049m);
        resultado.Should().NotBe(Math.Round(resultado, 2));
    }

    [Fact]
    public void CalcularPorcentajeGanancia_SiSeAplicaDeVueltaConElMarkupExacto_RecuperaElPrecioOriginal()
    {
        var porcentaje = Articulo.CalcularPorcentajeGanancia(833m, 1003m);

        var precio = Articulo.CalcularPrecioVenta(833m, porcentaje, RedondeoPrecioEnum.EnteroMasCercano);

        precio.Should().Be(1003m);
    }

    [Fact]
    public void CalcularPorcentajeGanancia_PrecioMenorQueElCosto_LanzaArgumentOutOfRangeException()
    {
        var act = () => Articulo.CalcularPorcentajeGanancia(100m, 99m);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("precioVenta");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CalcularPorcentajeGanancia_CostoNoPositivo_LanzaArgumentOutOfRangeException(decimal costo)
    {
        var act = () => Articulo.CalcularPorcentajeGanancia(costo, 100m);

        act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("costoReposicion");
    }

    [Fact]
    public void FijarPrecioVenta_PrecioValido_ConservaElPrecioTalCualYDerivaElMarkup()
    {
        var articulo = new Articulo { CostoReposicion = 1000m, PorcentajeGanancia = 40m, PrecioVenta = 1400m };

        // 1003 no es múltiplo de 5 ni de 10: ninguna política de redondeo lo toca.
        articulo.FijarPrecioVenta(1003m);

        articulo.PrecioVenta.Should().Be(1003m);
        articulo.PorcentajeGanancia.Should().Be(Articulo.CalcularPorcentajeGanancia(1000m, 1003m));
    }

    [Fact]
    public void ActualizarCostoYRecalcularPrecio_MismoCosto_ConservaElPrecioFijadoAMano()
    {
        var articulo = new Articulo { CostoReposicion = 12m, PorcentajeGanancia = 40m, PrecioVenta = 100m };
        articulo.FijarPrecioVenta(20m);

        articulo.ActualizarCostoYRecalcularPrecio(12m, RedondeoPrecioEnum.MultiploDe100Superior);

        articulo.PrecioVenta.Should().Be(20m);
    }

    [Fact]
    public void ActualizarCostoYRecalcularPrecio_OtroCosto_VuelveAAplicarLaPolitica()
    {
        var articulo = new Articulo { CostoReposicion = 12m, PorcentajeGanancia = 40m, PrecioVenta = 100m };
        articulo.FijarPrecioVenta(20m);

        articulo.ActualizarCostoYRecalcularPrecio(13m, RedondeoPrecioEnum.MultiploDe100Superior);

        articulo.PrecioVenta.Should().Be(100m);
    }

    [Theory]
    [InlineData(66.6667, 20)]  // El markup vuelve de la base con 4 decimales: es el mismo dato
    [InlineData(70, 100)]
    public void ActualizarDatos_ProductoConPrecioFijadoAMano_SoloRecalculaSiCambiaElMarkup(decimal markup, decimal esperado)
    {
        var articulo = new Articulo { CostoReposicion = 12m, PorcentajeGanancia = 40m, PrecioVenta = 100m };
        articulo.FijarPrecioVenta(20m);

        articulo.ActualizarDatos(
            "Caramelo", null, null, null, 12m, markup, 1, 0, false, RedondeoPrecioEnum.MultiploDe100Superior);

        articulo.PrecioVenta.Should().Be(esperado);
    }

    [Fact]
    public void FijarPrecioVenta_PrecioMenorQueElCosto_LanzaDomainExceptionSinCambiar()
    {
        var articulo = new Articulo { CostoReposicion = 1000m, PorcentajeGanancia = 40m, PrecioVenta = 1400m };

        var act = () => articulo.FijarPrecioVenta(999m);

        act.Should().Throw<DomainException>().WithMessage("*menor que el costo*");
        articulo.PrecioVenta.Should().Be(1400m);
        articulo.PorcentajeGanancia.Should().Be(40m);
    }

    [Fact]
    public void FijarPrecioVenta_SinCosto_LanzaDomainExceptionSinCambiar()
    {
        var articulo = new Articulo { CostoReposicion = 0m, PorcentajeGanancia = 40m, PrecioVenta = 0m };

        var act = () => articulo.FijarPrecioVenta(500m);

        act.Should().Throw<DomainException>().WithMessage("*sin costo*");
        articulo.PrecioVenta.Should().Be(0m);
    }

    [Theory]
    [InlineData(45.0, 1000, 0.05)]  // 0,045: punto medio, con ToEven daría 0,04
    [InlineData(1000.0, 100, 10.0)]
    [InlineData(100.0, 3, 33.33)]
    [InlineData(250.0, 1, 250.0)]
    public void CalcularCostoPresentacion_ValoresValidos_DivideYRedondeaAlejandoseDeCero(
        decimal costoOrigen,
        int unidadesPorOrigen,
        decimal costoEsperado)
    {
        // Act
        var resultado = Articulo.CalcularCostoPresentacion(costoOrigen, unidadesPorOrigen);

        // Assert
        resultado.Should().Be(costoEsperado);
    }

    [Fact]
    public void CalcularCostoPresentacion_CostoNegativo_LanzaArgumentOutOfRangeException()
    {
        // Act
        var act = () => Articulo.CalcularCostoPresentacion(-1m, 10);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CalcularCostoPresentacion_UnidadesMenoresAUno_LanzaArgumentOutOfRangeException(int unidadesPorOrigen)
    {
        // Act
        var act = () => Articulo.CalcularCostoPresentacion(100m, unidadesPorOrigen);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ---------- Atomicidad de los métodos de costo (H-08) ----------

    [Fact]
    public void ActualizarCostoYRecalcularPrecio_CostoNegativo_NoModificaCostoNiPrecio()
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Goma de borrar",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m
        };

        // Act
        var act = () => articulo.ActualizarCostoYRecalcularPrecio(-10m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
        articulo.CostoReposicion.Should().Be(100m);
        articulo.PrecioVenta.Should().Be(150m);
    }

    [Fact]
    public void ActualizarDatos_CodigoConLetras_LanzaDomainExceptionSinModificarNingunCampo()
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Original",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m
        };

        // Act
        var act = () => articulo.ActualizarDatos(
            descripcion: "Modificado",
            idCategoria: null,
            idMarca: null,
            codigoBarras: "SOBRE-U",
            costoReposicion: 200m,
            porcentajeGanancia: 50m,
            stockActual: 0,
            stockMinimo: 1,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*solo admite dígitos*");
        articulo.Descripcion.Should().Be("Original");
        articulo.CostoReposicion.Should().Be(100m);
    }

    [Fact]
    public void ActualizarDatos_CodigoInternoCorto_LoGuardaSinEspacios()
    {
        // Arrange: "11" es el código interno de fotocopias que el cajero tipea en el POS (M11)
        var servicio = new Articulo();

        // Act
        servicio.ActualizarDatos(
            descripcion: "Fotocopia simple",
            idCategoria: null,
            idMarca: null,
            codigoBarras: " 11 ",
            costoReposicion: 20m,
            porcentajeGanancia: 50m,
            stockActual: 0,
            stockMinimo: 0,
            esServicio: true, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        servicio.CodigoBarras.Should().Be("11");
    }

    [Fact]
    public void ActualizarDatos_GananciaNegativa_NoModificaNingunCampo()
    {
        // Arrange
        var articulo = new Articulo
        {
            Descripcion = "Original",
            CostoReposicion = 100m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 150m,
            StockActual = 10
        };

        // Act
        var act = () => articulo.ActualizarDatos(
            descripcion: "Modificado",
            idCategoria: null,
            idMarca: null,
            codigoBarras: "123",
            costoReposicion: 200m,
            porcentajeGanancia: -5m,
            stockActual: 99,
            stockMinimo: 1,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
        articulo.Descripcion.Should().Be("Original");
        articulo.CodigoBarras.Should().BeNull();
        articulo.CostoReposicion.Should().Be(100m);
        articulo.PrecioVenta.Should().Be(150m);
        articulo.StockActual.Should().Be(10);
    }

    // ---------- Presentaciones derivadas (RF-21) ----------

    [Fact]
    public void DefinirComoPresentacionDe_DatosValidos_VinculaOrigenYCalculaCostoYPrecio()
    {
        // Arrange
        var origen = CrearOrigen(id: 7, costo: 1000m);
        var derivado = new Articulo { Descripcion = "Sobre manila (unidad)", PorcentajeGanancia = 100m };

        // Act
        derivado.DefinirComoPresentacionDe(origen, 100, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        derivado.EsDerivado.Should().BeTrue();
        derivado.IdArticuloOrigen.Should().Be(7);
        derivado.ArticuloOrigen.Should().BeSameAs(origen);
        derivado.UnidadesPorOrigen.Should().Be(100);
        derivado.CostoReposicion.Should().Be(10m);
        derivado.PrecioVenta.Should().Be(20m); // markup propio del derivado
    }

    [Fact]
    public void DefinirComoPresentacionDe_OrigenNulo_LanzaArgumentNullException()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad" };

        // Act
        var act = () => derivado.DefinirComoPresentacionDe(null!, 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void DefinirComoPresentacionDe_UnidadesMenoresAUno_LanzaArgumentOutOfRangeException(int unidades)
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad" };

        // Act
        var act = () => derivado.DefinirComoPresentacionDe(CrearOrigen(), unidades, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
        derivado.EsDerivado.Should().BeFalse();
    }

    [Fact]
    public void DefinirComoPresentacionDe_MismaInstancia_LanzaDomainException()
    {
        // Arrange
        var articulo = CrearOrigen();

        // Act
        var act = () => articulo.DefinirComoPresentacionDe(articulo, 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*sí mismo*");
    }

    [Fact]
    public void DefinirComoPresentacionDe_MismoId_LanzaDomainException()
    {
        // Arrange
        var articulo = new Articulo { Id = 5, Descripcion = "Pack" };
        var mismoArticuloOtraInstancia = CrearOrigen(id: 5);

        // Act
        var act = () => articulo.DefinirComoPresentacionDe(mismoArticuloOtraInstancia, 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*sí mismo*");
    }

    [Fact]
    public void DefinirComoPresentacionDe_OrigenEsDerivado_LanzaDomainException()
    {
        // Arrange
        var origenDerivado = CrearOrigen(id: 2);
        origenDerivado.DefinirComoPresentacionDe(CrearOrigen(id: 1), 10, RedondeoPrecioEnum.EnteroMasCercano);
        var derivado = new Articulo { Descripcion = "Segundo nivel" };

        // Act
        var act = () => derivado.DefinirComoPresentacionDe(origenDerivado, 2, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*un solo nivel*");
        derivado.EsDerivado.Should().BeFalse();
    }

    [Fact]
    public void DefinirComoPresentacionDe_ArticuloVinculadoACatalogo_LanzaDomainException()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad" };
        var fuente = CrearFuente(id: 15, costo: 100m);
        fuente.AsignarArticulo(derivado);
        derivado.MarcarFuentePrincipal(fuente, RedondeoPrecioEnum.EnteroMasCercano);

        // Act
        var act = () => derivado.DefinirComoPresentacionDe(CrearOrigen(), 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*catálogo de proveedor*");
    }

    [Fact]
    public void DefinirComoPresentacionDe_DerivadoEsServicio_LanzaDomainException()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Plastificado", EsServicio = true };

        // Act
        var act = () => derivado.DefinirComoPresentacionDe(CrearOrigen(), 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*servicios*");
    }

    [Fact]
    public void DefinirComoPresentacionDe_OrigenEsServicio_LanzaDomainException()
    {
        // Arrange
        var origen = CrearOrigen();
        origen.EsServicio = true;
        var derivado = new Articulo { Descripcion = "Unidad" };

        // Act
        var act = () => derivado.DefinirComoPresentacionDe(origen, 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*servicios*");
    }

    [Fact]
    public void DefinirComoPresentacionDe_ArticuloYaEsOrigenDeOtros_LanzaDomainException()
    {
        // Arrange
        var articuloConPresentaciones = new Articulo { Id = 3, Descripcion = "Pack x10" };
        articuloConPresentaciones.Presentaciones.Add(new Articulo { Descripcion = "Unidad" });

        // Act
        var act = () => articuloConPresentaciones.DefinirComoPresentacionDe(CrearOrigen(id: 1), 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*ya es origen*");
    }

    [Fact]
    public void RecalcularCostoDesdeOrigen_Derivado_ActualizaCostoYPrecioConSuMarkup()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad", PorcentajeGanancia = 50m };
        derivado.DefinirComoPresentacionDe(CrearOrigen(costo: 1000m), 100, RedondeoPrecioEnum.EnteroMasCercano);

        // Act
        derivado.RecalcularCostoDesdeOrigen(2000m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        derivado.CostoReposicion.Should().Be(20m);
        derivado.PrecioVenta.Should().Be(30m);
    }

    [Fact]
    public void RecalcularCostoDesdeOrigen_CostoEditadoAMano_LoPisaConElCostoDerivado()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad", PorcentajeGanancia = 0m };
        derivado.DefinirComoPresentacionDe(CrearOrigen(costo: 1000m), 100, RedondeoPrecioEnum.EnteroMasCercano);
        derivado.ActualizarCostoYRecalcularPrecio(12.5m, RedondeoPrecioEnum.EnteroMasCercano); // edición manual

        // Act
        derivado.RecalcularCostoDesdeOrigen(1000m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        derivado.CostoReposicion.Should().Be(10m);
    }

    [Fact]
    public void RecalcularCostoDesdeOrigen_ArticuloNoDerivado_LanzaInvalidOperationException()
    {
        // Arrange
        var articulo = CrearOrigen();

        // Act
        var act = () => articulo.RecalcularCostoDesdeOrigen(500m, RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ActualizarDatos_DerivadoComoServicio_LanzaDomainException()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad" };
        derivado.DefinirComoPresentacionDe(CrearOrigen(), 10, RedondeoPrecioEnum.EnteroMasCercano);

        // Act
        var act = () => derivado.ActualizarDatos(
            descripcion: "Unidad",
            idCategoria: null,
            idMarca: null,
            codigoBarras: null,
            costoReposicion: 10m,
            porcentajeGanancia: 50m,
            stockActual: 0,
            stockMinimo: 0,
            esServicio: true, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*servicio*");
        derivado.EsServicio.Should().BeFalse();
    }

    [Fact]
    public void ActualizarDatos_DerivadoConCostoManual_PermiteEditarElCosto()
    {
        // Arrange
        var derivado = new Articulo { Descripcion = "Unidad" };
        derivado.DefinirComoPresentacionDe(CrearOrigen(costo: 1000m), 100, RedondeoPrecioEnum.EnteroMasCercano);

        // Act
        derivado.ActualizarDatos(
            descripcion: "Unidad",
            idCategoria: null,
            idMarca: null,
            codigoBarras: null,
            costoReposicion: 12.5m,
            porcentajeGanancia: 100m,
            stockActual: 0,
            stockMinimo: 0,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);

        // Assert
        derivado.CostoReposicion.Should().Be(12.5m);
        derivado.PrecioVenta.Should().Be(25m);
        derivado.EsDerivado.Should().BeTrue();
    }

    // ---------- Movimientos de stock ----------

    [Fact]
    public void DescontarStock_StockSuficiente_RestaLaCantidad()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Lápiz", StockActual = 10 };

        // Act
        articulo.DescontarStock(4);

        // Assert
        articulo.StockActual.Should().Be(6);
    }

    [Fact]
    public void DescontarStock_TodoElStock_DejaStockEnCero()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Lápiz", StockActual = 3 };

        // Act
        articulo.DescontarStock(3);

        // Assert
        articulo.StockActual.Should().Be(0);
    }

    [Fact]
    public void DescontarStock_StockInsuficiente_LanzaExcepcionSinModificarElStock()
    {
        // Arrange
        var articulo = new Articulo { Id = 8, Descripcion = "Lápiz", StockActual = 2 };

        // Act
        var act = () => articulo.DescontarStock(5);

        // Assert
        act.Should().Throw<StockInsuficienteException>()
            .Which.CantidadSolicitada.Should().Be(5);
        articulo.StockActual.Should().Be(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void DescontarStock_CantidadMenorAUno_LanzaArgumentOutOfRangeException(int cantidad)
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Lápiz", StockActual = 10 };

        // Act
        var act = () => articulo.DescontarStock(cantidad);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
        articulo.StockActual.Should().Be(10);
    }

    [Fact]
    public void DescontarStock_Servicio_LanzaDomainException()
    {
        // Arrange
        var servicio = new Articulo { Descripcion = "Fotocopia", EsServicio = true };

        // Act
        var act = () => servicio.DescontarStock(1);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*servicio*");
    }

    [Fact]
    public void VerificarStockDisponible_StockSuficiente_NoLanzaNiModificaElStock()
    {
        // Arrange
        var articulo = new Articulo { Id = 8, Descripcion = "Lápiz", StockActual = 5 };

        // Act
        var act = () => articulo.VerificarStockDisponible(5);

        // Assert
        act.Should().NotThrow();
        articulo.StockActual.Should().Be(5);
    }

    [Fact]
    public void VerificarStockDisponible_StockInsuficiente_LanzaStockInsuficienteException()
    {
        // Arrange
        var articulo = new Articulo { Id = 8, Descripcion = "Lápiz", StockActual = 2 };

        // Act
        var act = () => articulo.VerificarStockDisponible(3);

        // Assert
        act.Should().Throw<StockInsuficienteException>()
            .Which.StockActual.Should().Be(2);
        articulo.StockActual.Should().Be(2);
    }

    [Fact]
    public void IncrementarStock_CantidadValida_SumaLaCantidad()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Lápiz", StockActual = 10 };

        // Act
        articulo.IncrementarStock(5);

        // Assert
        articulo.StockActual.Should().Be(15);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void IncrementarStock_CantidadMenorAUno_LanzaArgumentOutOfRangeException(int cantidad)
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Lápiz", StockActual = 10 };

        // Act
        var act = () => articulo.IncrementarStock(cantidad);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
        articulo.StockActual.Should().Be(10);
    }

    [Fact]
    public void IncrementarStock_Servicio_LanzaDomainException()
    {
        // Arrange
        var servicio = new Articulo { Descripcion = "Fotocopia", EsServicio = true };

        // Act
        var act = () => servicio.IncrementarStock(1);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*servicio*");
    }

    [Fact]
    public void IncrementarStock_Desborde_LanzaOverflowExceptionSinModificarElStock()
    {
        // Arrange
        var articulo = new Articulo { Descripcion = "Lápiz", StockActual = int.MaxValue };

        // Act
        var act = () => articulo.IncrementarStock(1);

        // Assert
        act.Should().Throw<OverflowException>();
        articulo.StockActual.Should().Be(int.MaxValue);
    }

    [Fact]
    public void Clasificar_SugerenciasConfirmadas_AsignaIdentificadoresYOrigenes()
    {
        var articulo = new Articulo { Descripcion = "Mochila" };

        articulo.Clasificar(4, OrigenClasificacionEnum.SugerenciaAceptada, 7, OrigenClasificacionEnum.SugerenciaCorregida);

        articulo.IdCategoria.Should().Be(4);
        articulo.OrigenCategoria.Should().Be(OrigenClasificacionEnum.SugerenciaAceptada);
        articulo.IdMarca.Should().Be(7);
        articulo.OrigenMarca.Should().Be(OrigenClasificacionEnum.SugerenciaCorregida);
    }

    [Fact]
    public void Clasificar_SinMarcaConOrigen_RegistraSinMarcaConfirmada()
    {
        var articulo = new Articulo { Descripcion = "Pelota" };

        articulo.Clasificar(4, OrigenClasificacionEnum.Manual, null, OrigenClasificacionEnum.SugerenciaAceptada);

        articulo.IdMarca.Should().BeNull();
        articulo.OrigenMarca.Should().Be(OrigenClasificacionEnum.SugerenciaAceptada);
    }

    [Fact]
    public void Clasificar_SinOrigenes_DejaElArticuloSinClasificar()
    {
        var articulo = new Articulo { Descripcion = "Pelota" };
        articulo.Clasificar(4, OrigenClasificacionEnum.Manual, 7, OrigenClasificacionEnum.Manual);

        articulo.Clasificar(null, null, null, null);

        articulo.IdCategoria.Should().BeNull();
        articulo.OrigenCategoria.Should().BeNull();
        articulo.IdMarca.Should().BeNull();
        articulo.OrigenMarca.Should().BeNull();
    }

    [Theory]
    [InlineData(4, null)]
    [InlineData(null, OrigenClasificacionEnum.Manual)]
    public void Clasificar_CategoriaYOrigenNoVanJuntos_LanzaDomainException(int? idCategoria, OrigenClasificacionEnum? origen)
    {
        var articulo = new Articulo { Descripcion = "Pelota" };

        var accion = () => articulo.Clasificar(idCategoria, origen, null, null);

        accion.Should().Throw<DomainException>();
        articulo.OrigenCategoria.Should().BeNull();
    }

    [Fact]
    public void Clasificar_MarcaSinOrigen_LanzaDomainException()
    {
        var articulo = new Articulo { Descripcion = "Pelota" };

        var accion = () => articulo.Clasificar(null, null, 7, null);

        accion.Should().Throw<DomainException>();
        articulo.IdMarca.Should().BeNull();
    }

    [Fact]
    public void Clasificar_OrigenFueraDelEnum_LanzaArgumentOutOfRangeException()
    {
        var articulo = new Articulo { Descripcion = "Pelota" };

        var accion = () => articulo.Clasificar(4, (OrigenClasificacionEnum)99, null, null);

        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(null, -1)]
    public void Clasificar_IdentificadorNoPositivo_LanzaArgumentOutOfRangeException(int? idCategoria, int? idMarca)
    {
        var articulo = new Articulo { Descripcion = "Pelota" };

        var accion = () => articulo.Clasificar(
            idCategoria,
            OrigenClasificacionEnum.Manual,
            idMarca,
            OrigenClasificacionEnum.Manual);

        accion.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ActualizarDatos_ClasificacionSinCambios_ConservaElOrigen()
    {
        var articulo = new Articulo { Descripcion = "Mochila" };
        articulo.Clasificar(4, OrigenClasificacionEnum.SugerenciaAceptada, 7, OrigenClasificacionEnum.SugerenciaCorregida);

        ActualizarClasificacion(articulo, idCategoria: 4, idMarca: 7);

        articulo.OrigenCategoria.Should().Be(OrigenClasificacionEnum.SugerenciaAceptada);
        articulo.OrigenMarca.Should().Be(OrigenClasificacionEnum.SugerenciaCorregida);
    }

    [Fact]
    public void ActualizarDatos_ClasificacionCambiada_PasaAOrigenManual()
    {
        var articulo = new Articulo { Descripcion = "Mochila" };
        articulo.Clasificar(4, OrigenClasificacionEnum.SugerenciaAceptada, 7, OrigenClasificacionEnum.SugerenciaAceptada);

        ActualizarClasificacion(articulo, idCategoria: 5, idMarca: 8);

        articulo.OrigenCategoria.Should().Be(OrigenClasificacionEnum.Manual);
        articulo.OrigenMarca.Should().Be(OrigenClasificacionEnum.Manual);
    }

    [Fact]
    public void ActualizarDatos_QuitaCategoriaYMarca_CategoriaSinClasificarYSinMarcaConfirmada()
    {
        var articulo = new Articulo { Descripcion = "Mochila" };
        articulo.Clasificar(4, OrigenClasificacionEnum.SugerenciaAceptada, 7, OrigenClasificacionEnum.SugerenciaAceptada);

        ActualizarClasificacion(articulo, idCategoria: null, idMarca: null);

        articulo.IdCategoria.Should().BeNull();
        articulo.OrigenCategoria.Should().BeNull();
        articulo.IdMarca.Should().BeNull();
        articulo.OrigenMarca.Should().Be(OrigenClasificacionEnum.Manual);
    }

    [Fact]
    public void ActualizarDatos_ArticuloNuevoSinClasificacion_QuedaSinClasificar()
    {
        var articulo = new Articulo();

        ActualizarClasificacion(articulo, idCategoria: null, idMarca: null);

        articulo.OrigenCategoria.Should().BeNull();
        articulo.OrigenMarca.Should().BeNull();
    }

    private static void ActualizarClasificacion(Articulo articulo, int? idCategoria, int? idMarca)
    {
        articulo.ActualizarDatos(
            descripcion: "Mochila escolar",
            idCategoria: idCategoria,
            idMarca: idMarca,
            codigoBarras: null,
            costoReposicion: 100m,
            porcentajeGanancia: 50m,
            stockActual: 1,
            stockMinimo: 0,
            esServicio: false, redondeo: RedondeoPrecioEnum.EnteroMasCercano);
    }

    private static Articulo CrearArticuloConFuentes(int id)
    {
        return new Articulo
        {
            Id = id,
            Descripcion = "Cuaderno Rivadavia",
            CostoReposicion = 1000m,
            PorcentajeGanancia = 50m,
            PrecioVenta = 1500m
        };
    }

    private static CatalogoProveedor CrearFuente(int id, decimal costo)
    {
        return new CatalogoProveedor
        {
            Id = id,
            IdProveedor = 1,
            CodigoProveedor = $"COD-{id}",
            DescripcionProveedor = "Cuaderno Rivadavia ABC",
            CostoReposicion = costo
        };
    }

    private static Articulo CrearOrigen(int id = 1, decimal costo = 1000m)
    {
        return new Articulo
        {
            Id = id,
            Descripcion = "Sobre manila (pack x100)",
            CostoReposicion = costo,
            PorcentajeGanancia = 40m,
            PrecioVenta = Articulo.CalcularPrecioVenta(costo, 40m, RedondeoPrecioEnum.EnteroMasCercano),
            StockActual = 5
        };
    }

    // ---------- Tratamiento de IVA (FE-06, FE-08) ----------

    [Fact]
    public void TratamientoIva_ArticuloNuevo_EsGravado21PorDefecto()
    {
        new Articulo().TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado21);
    }

    [Theory]
    [InlineData(TratamientoIvaEnum.Gravado10_5)]
    [InlineData(TratamientoIvaEnum.Exento)]
    public void CambiarTratamientoIva_ArticuloNoDerivado_LoAsigna(TratamientoIvaEnum tratamiento)
    {
        var articulo = CrearOrigen();

        articulo.CambiarTratamientoIva(tratamiento);

        articulo.TratamientoIva.Should().Be(tratamiento);
    }

    [Fact]
    public void CambiarTratamientoIva_ValorInexistente_LanzaDomainException()
    {
        var articulo = CrearOrigen();

        var act = () => articulo.CambiarTratamientoIva((TratamientoIvaEnum)99);

        act.Should().Throw<DomainException>();
        articulo.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado21);
    }

    [Fact]
    public void CambiarTratamientoIva_PresentacionDerivada_LanzaDomainException()
    {
        var origen = CrearOrigen(id: 7);
        var derivado = new Articulo { Descripcion = "Sobre (unidad)", PorcentajeGanancia = 100m };
        derivado.DefinirComoPresentacionDe(origen, 100, RedondeoPrecioEnum.EnteroMasCercano);

        var act = () => derivado.CambiarTratamientoIva(TratamientoIvaEnum.Exento);

        act.Should().Throw<DomainException>().WithMessage("*origen*");
    }

    [Fact]
    public void DefinirComoPresentacionDe_OrigenConIvaReducido_CopiaElTratamiento()
    {
        var origen = CrearOrigen(id: 7);
        origen.CambiarTratamientoIva(TratamientoIvaEnum.Gravado10_5);
        var derivado = new Articulo { Descripcion = "Sobre (unidad)", PorcentajeGanancia = 100m };

        derivado.DefinirComoPresentacionDe(origen, 100, RedondeoPrecioEnum.EnteroMasCercano);

        derivado.TratamientoIva.Should().Be(TratamientoIvaEnum.Gravado10_5);
    }

    [Fact]
    public void HeredarTratamientoIvaDe_OrigenCambiado_CopiaElNuevoTratamiento()
    {
        var origen = CrearOrigen(id: 7);
        var derivado = new Articulo { Descripcion = "Sobre (unidad)", PorcentajeGanancia = 100m };
        derivado.DefinirComoPresentacionDe(origen, 100, RedondeoPrecioEnum.EnteroMasCercano);
        origen.CambiarTratamientoIva(TratamientoIvaEnum.Exento);

        derivado.HeredarTratamientoIvaDe(origen);

        derivado.TratamientoIva.Should().Be(TratamientoIvaEnum.Exento);
    }

    [Fact]
    public void HeredarTratamientoIvaDe_ArticuloQueNoEsSuOrigen_LanzaDomainException()
    {
        var origen = CrearOrigen(id: 7);
        var derivado = new Articulo { Descripcion = "Sobre (unidad)", PorcentajeGanancia = 100m };
        derivado.DefinirComoPresentacionDe(origen, 100, RedondeoPrecioEnum.EnteroMasCercano);
        var otro = CrearOrigen(id: 8);

        var act = () => derivado.HeredarTratamientoIvaDe(otro);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void HeredarTratamientoIvaDe_ArticuloNoDerivado_LanzaDomainException()
    {
        var articulo = CrearOrigen(id: 7);

        var act = () => articulo.HeredarTratamientoIvaDe(CrearOrigen(id: 8));

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void HeredarTratamientoIvaDe_OrigenNulo_LanzaArgumentNullException()
    {
        var act = () => CrearOrigen().HeredarTratamientoIvaDe(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ActualizarDatos_ServicioConPrecioManual_FijaElPrecioYDejaCostoYMarkupEnCero()
    {
        // Arrange: el costo de una fotocopia (tinta, electricidad, desgaste) no es calculable
        var servicio = new Articulo();

        // Act
        servicio.ActualizarDatos(
            descripcion: "Fotocopia simple",
            idCategoria: null,
            idMarca: null,
            codigoBarras: "11",
            costoReposicion: 30m,
            porcentajeGanancia: 50m,
            stockActual: 5,
            stockMinimo: 2,
            esServicio: true,
            redondeo: RedondeoPrecioEnum.EnteroMasCercano,
            precioVenta: 120.5m);

        // Assert
        servicio.PrecioVenta.Should().Be(120.5m); // el precio manual no pasa por la política de redondeo a pesos: se respeta lo cargado
        servicio.CostoReposicion.Should().Be(0m);
        servicio.PorcentajeGanancia.Should().Be(0m);
        servicio.StockActual.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ActualizarDatos_ServicioConPrecioManualNoPositivo_LanzaDomainExceptionYNoModifica(int precio)
    {
        // Arrange
        var servicio = new Articulo { Descripcion = "Anillado", PrecioVenta = 500m, EsServicio = true };

        // Act
        var act = () => servicio.ActualizarDatos(
            "Anillado", null, null, null, 0m, 0m, 0, 0, true, RedondeoPrecioEnum.EnteroMasCercano, precio);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*mayor a cero*");
        servicio.PrecioVenta.Should().Be(500m);
    }

    [Fact]
    public void ActualizarDatos_ProductoConPrecioManual_LanzaDomainExceptionYNoModifica()
    {
        // Arrange: el precio de un producto siempre se deriva de su costo (RF-04)
        var producto = new Articulo { Descripcion = "Cuaderno", PrecioVenta = 140m };

        // Act
        var act = () => producto.ActualizarDatos(
            "Cuaderno", null, null, null, 100m, 40m, 1, 0, false, RedondeoPrecioEnum.EnteroMasCercano, 999m);

        // Assert
        act.Should().Throw<DomainException>().WithMessage("*Solo un servicio*");
        producto.PrecioVenta.Should().Be(140m);
    }

    [Fact]
    public void ReemplazarCodigosAdicionales_ConNuevosYAusentes_AgregaYDaDeBaja()
    {
        var articulo = new Articulo { CodigoBarras = "1" };
        articulo.ReemplazarCodigosAdicionales(["2", "3"]);

        articulo.ReemplazarCodigosAdicionales(["3", " 4 ", ""]);

        articulo.CodigosAdicionales.Where(c => !c.IsDeleted).Select(c => c.Codigo).Should().Equal("3", "4");
        articulo.CodigosAdicionales.Single(c => c.Codigo == "2").IsDeleted.Should().BeTrue();
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2", "2")]
    [InlineData("ABC")]
    public void ReemplazarCodigosAdicionales_RepetidoOInvalido_LanzaSinCambiarNada(params string[] codigos)
    {
        var articulo = new Articulo { CodigoBarras = "1" };
        articulo.ReemplazarCodigosAdicionales(["9"]);

        var act = () => articulo.ReemplazarCodigosAdicionales(codigos);

        act.Should().Throw<DomainException>();
        articulo.CodigosAdicionales.Should().ContainSingle(c => c.Codigo == "9" && !c.IsDeleted);
    }

    [Fact]
    public void ReemplazarCodigosAdicionales_SinCodigoPrincipal_LanzaDomainException()
    {
        var act = () => new Articulo().ReemplazarCodigosAdicionales(["2"]);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void MarkAsDeleted_ConCodigosAdicionales_TambienLosDaDeBaja()
    {
        var articulo = new Articulo { CodigoBarras = "1" };
        articulo.ReemplazarCodigosAdicionales(["2"]);

        articulo.MarkAsDeleted();

        articulo.CodigosAdicionales.Should().OnlyContain(c => c.IsDeleted);
    }
}
