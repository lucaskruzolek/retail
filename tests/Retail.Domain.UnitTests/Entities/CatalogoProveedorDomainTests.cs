using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

/// <summary>
/// Pruebas unitarias para la entidad interna de catálogo de proveedor.
/// </summary>
public class CatalogoProveedorDomainTests
{
    [Fact]
    public void ActualizarPrecio_ConPrecioValido_ActualizaCostoYFechaActualizacionUtc()
    {
        // Arrange
        var fechaInicial = DateTime.UtcNow.AddDays(-5);
        var item = new CatalogoProveedor
        {
            IdProveedor = 1,
            CodigoProveedor = "COD-001",
            DescripcionProveedor = "Cuaderno Rivadavia ABC",
            CostoReposicion = 2500m,
            FechaActualizacion = fechaInicial
        };

        var fechaAntes = DateTime.UtcNow.AddSeconds(-1);

        // Act
        item.ActualizarPrecio(3200.50m, "Cuaderno Rivadavia Tapa Dura", "7791234567890");

        // Assert
        item.CostoReposicion.Should().Be(3200.50m);
        item.DescripcionProveedor.Should().Be("Cuaderno Rivadavia Tapa Dura");
        item.CodigoBarras.Should().Be("7791234567890");
        item.FechaActualizacion.Should().BeOnOrAfter(fechaAntes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(-0.01)]
    public void ActualizarPrecio_ConPrecioMenorOIgualACero_LanzaArgumentOutOfRangeException(decimal precioInvalido)
    {
        // Arrange
        var item = new CatalogoProveedor
        {
            IdProveedor = 1,
            CodigoProveedor = "COD-001",
            DescripcionProveedor = "Resma A4",
            CostoReposicion = 4500m
        };

        // Act
        var act = () => item.ActualizarPrecio(precioInvalido);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("*nuevoCosto*");
    }

    [Fact]
    public void ActualizarPrecio_ConDescripcionNulaOEnBlanco_ConservaDescripcionOriginal()
    {
        // Arrange
        var item = new CatalogoProveedor
        {
            IdProveedor = 1,
            CodigoProveedor = "COD-001",
            DescripcionProveedor = "Lapicera BIC Azul",
            CostoReposicion = 100m,
            CodigoBarras = "123456"
        };

        // Act
        item.ActualizarPrecio(150m, "   ", null);

        // Assert
        item.CostoReposicion.Should().Be(150m);
        item.DescripcionProveedor.Should().Be("Lapicera BIC Azul");
        item.CodigoBarras.Should().Be("123456");
    }

    [Fact]
    public void ActualizarPrecio_ConTextosDeClasificacion_LosGuardaComoVienenConEspaciosNormalizados()
    {
        var item = CrearItem();

        item.ActualizarPrecio(150m, rubroProveedor: " Escolar ", categoriaProveedor: "Cuadernos  T/D", marcaProveedor: "Rivadavia");

        item.RubroProveedor.Should().Be("Escolar");
        item.CategoriaProveedor.Should().Be("Cuadernos T/D");
        item.MarcaProveedor.Should().Be("Rivadavia");
    }

    [Fact]
    public void ActualizarPrecio_SinTextosDeClasificacion_ConservaLosAnteriores()
    {
        var item = CrearItem();
        item.ActualizarPrecio(150m, rubroProveedor: "Escolar", categoriaProveedor: "Cuadernos", marcaProveedor: "Rivadavia");

        item.ActualizarPrecio(200m, rubroProveedor: "  ", categoriaProveedor: null, marcaProveedor: "");

        item.CostoReposicion.Should().Be(200m);
        item.RubroProveedor.Should().Be("Escolar");
        item.CategoriaProveedor.Should().Be("Cuadernos");
        item.MarcaProveedor.Should().Be("Rivadavia");
    }

    [Fact]
    public void ActualizarPrecio_TextoDeClasificacionDemasiadoLargo_LanzaDomainExceptionSinModificarNada()
    {
        var item = CrearItem();
        var fechaAnterior = item.FechaActualizacion;

        var act = () => item.ActualizarPrecio(
            999m,
            "Descripción nueva",
            "7790000000001",
            categoriaProveedor: new string('A', 101));

        act.Should().Throw<DomainException>();
        item.CostoReposicion.Should().Be(100m);
        item.DescripcionProveedor.Should().Be("Resma A4");
        item.CodigoBarras.Should().BeNull();
        item.CategoriaProveedor.Should().BeNull();
        item.FechaActualizacion.Should().Be(fechaAnterior);
    }

    [Fact]
    public void ActualizarClasificacionDelProveedor_ItemNuevo_RegistraLosTextosSinTocarElPrecio()
    {
        var item = CrearItem();

        item.ActualizarClasificacionDelProveedor("Escolar", null, " Rivadavia ");

        item.RubroProveedor.Should().Be("Escolar");
        item.CategoriaProveedor.Should().BeNull();
        item.MarcaProveedor.Should().Be("Rivadavia");
        item.CostoReposicion.Should().Be(100m);
    }

    [Fact]
    public void ActualizarClasificacionDelProveedor_UnTextoDemasiadoLargo_LanzaDomainExceptionSinAsignarLosOtros()
    {
        var item = CrearItem();

        var act = () => item.ActualizarClasificacionDelProveedor("Escolar", "Cuadernos", new string('A', 101));

        act.Should().Throw<DomainException>();
        item.RubroProveedor.Should().BeNull();
        item.CategoriaProveedor.Should().BeNull();
    }

    // ---------- Fuentes múltiples (Track 4.3, A-1, A-16, J1) ----------

    [Fact]
    public void AsignarArticulo_ItemLibre_LoRegistraComoFuenteDelArticulo()
    {
        var item = CrearItem();
        var articulo = new Articulo { Id = 7, Descripcion = "Resma A4" };

        item.AsignarArticulo(articulo);

        item.IdArticulo.Should().Be(7);
        item.EstaVinculado.Should().BeTrue();
        item.EsFuenteDe(articulo).Should().BeTrue();
    }

    [Fact]
    public void AsignarArticulo_ArticuloNuevoSinId_LoEnlazaPorLaNavegacion()
    {
        var item = CrearItem();
        var articulo = new Articulo { Descripcion = "Resma A4" };

        item.AsignarArticulo(articulo);

        item.IdArticulo.Should().BeNull();
        item.Articulo.Should().BeSameAs(articulo);
        item.EstaVinculado.Should().BeTrue();
        item.EsFuenteDe(articulo).Should().BeTrue();
    }

    [Fact]
    public void AsignarArticulo_MismoArticulo_NoCambiaNada()
    {
        var item = CrearItem();
        var articulo = new Articulo { Id = 7, Descripcion = "Resma A4" };
        item.AsignarArticulo(articulo);

        var act = () => item.AsignarArticulo(articulo);

        act.Should().NotThrow();
        item.IdArticulo.Should().Be(7);
    }

    [Fact]
    public void AsignarArticulo_ItemFuenteDeOtroArticulo_LanzaDomainExceptionYConservaElVinculo()
    {
        var item = CrearItem();
        item.AsignarArticulo(new Articulo { Id = 7, Descripcion = "Resma A4" });

        var act = () => item.AsignarArticulo(new Articulo { Id = 8, Descripcion = "Resma A4 Autor" });

        act.Should().Throw<DomainException>().WithMessage("*ya es fuente de otro artículo*");
        item.IdArticulo.Should().Be(7);
    }

    [Fact]
    public void AsignarArticulo_PresentacionDerivada_LanzaDomainException()
    {
        var item = CrearItem();
        var derivado = new Articulo { Id = 9, Descripcion = "Hoja suelta", IdArticuloOrigen = 7, UnidadesPorOrigen = 500 };

        var act = () => item.AsignarArticulo(derivado);

        act.Should().Throw<DomainException>().WithMessage("*presentación derivada*");
        item.EstaVinculado.Should().BeFalse();
    }

    [Fact]
    public void AsignarArticulo_Servicio_LanzaDomainExceptionYNoLoVincula()
    {
        var item = CrearItem();
        var servicio = new Articulo { Id = 9, Descripcion = "Anillado", EsServicio = true };

        var act = () => item.AsignarArticulo(servicio);

        act.Should().Throw<DomainException>().WithMessage("*no puede tener fuentes*");
        item.EstaVinculado.Should().BeFalse();
    }

    [Fact]
    public void AsignarArticulo_ArticuloNulo_LanzaArgumentNullException()
    {
        var item = CrearItem();

        var act = () => item.AsignarArticulo(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void EsFuenteDe_OtraInstanciaConElMismoId_DevuelveTrue()
    {
        // Simula el artículo materializado de nuevo por EF Core: misma fila, otra instancia.
        var item = CrearItem();
        item.AsignarArticulo(new Articulo { Id = 7, Descripcion = "Resma A4" });

        item.EsFuenteDe(new Articulo { Id = 7, Descripcion = "Resma A4" }).Should().BeTrue();
        item.EsFuenteDe(new Articulo { Id = 8, Descripcion = "Otra" }).Should().BeFalse();
    }

    [Fact]
    public void LiberarArticulo_ItemVinculado_QuedaLibreYSePuedeAsignarAOtro()
    {
        var item = CrearItem();
        item.AsignarArticulo(new Articulo { Id = 7, Descripcion = "Resma A4" });

        item.LiberarArticulo();
        item.AsignarArticulo(new Articulo { Id = 8, Descripcion = "Resma A4 Autor" });

        item.IdArticulo.Should().Be(8);
    }

    [Fact]
    public void RegistrarClasificacionSugerida_ConIds_GuardaSugerenciaYFechaUtc()
    {
        var item = CrearItem();
        var antes = DateTime.UtcNow.AddSeconds(-1);

        item.RegistrarClasificacionSugerida(4, 9);

        item.IdCategoriaSugerida.Should().Be(4);
        item.IdMarcaSugerida.Should().Be(9);
        item.FechaClasificacion.Should().BeOnOrAfter(antes);
        item.ClasificacionPendiente.Should().BeFalse();
    }

    [Fact]
    public void RegistrarClasificacionSugerida_SinIds_QuedaFechadoSinCategoriaNiMarca()
    {
        var item = CrearItem();

        item.RegistrarClasificacionSugerida(null, null);

        item.IdCategoriaSugerida.Should().BeNull();
        item.IdMarcaSugerida.Should().BeNull();
        item.ClasificacionPendiente.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(null, 0)]
    [InlineData(null, -3)]
    public void RegistrarClasificacionSugerida_ConIdNoPositivo_LanzaArgumentOutOfRangeException(int? idCategoria, int? idMarca)
    {
        var item = CrearItem();

        var act = () => item.RegistrarClasificacionSugerida(idCategoria, idMarca);

        act.Should().Throw<ArgumentOutOfRangeException>();
        item.ClasificacionPendiente.Should().BeTrue();
    }

    [Fact]
    public void ActualizarPrecio_CambiaLaDescripcion_DejaLaClasificacionPendienteYSinSugerencia()
    {
        var item = CrearItemClasificado();

        item.ActualizarPrecio(120m, "Resma A4 Autor");

        item.ClasificacionPendiente.Should().BeTrue();
        item.IdCategoriaSugerida.Should().BeNull();
        item.IdMarcaSugerida.Should().BeNull();
    }

    [Fact]
    public void ActualizarPrecio_CambiaSoloElCosto_ConservaLaClasificacion()
    {
        var item = CrearItemClasificado();

        item.ActualizarPrecio(120m);

        item.ClasificacionPendiente.Should().BeFalse();
        item.IdCategoriaSugerida.Should().Be(4);
        item.IdMarcaSugerida.Should().Be(9);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ActualizarPrecio_ConDescripcionVacia_ConservaLaClasificacion(string? descripcion)
    {
        var item = CrearItemClasificado();

        item.ActualizarPrecio(120m, descripcion);

        item.ClasificacionPendiente.Should().BeFalse();
    }

    [Fact]
    public void ActualizarPrecio_MismaDescripcionConEspaciosDeMas_ConservaLaClasificacion()
    {
        var item = CrearItemClasificado();

        item.ActualizarPrecio(120m, "  Resma A4  ");

        item.ClasificacionPendiente.Should().BeFalse();
        item.IdCategoriaSugerida.Should().Be(4);
    }

    [Fact]
    public void ActualizarPrecio_CambiaElCodigoDeBarras_DejaLaClasificacionPendiente()
    {
        var item = CrearItemClasificado();

        item.ActualizarPrecio(100m, codigoBarras: "7791234567890");

        item.ClasificacionPendiente.Should().BeTrue();
    }

    [Fact]
    public void ActualizarPrecio_CambiaLaMarcaDelProveedor_DejaLaClasificacionPendiente()
    {
        var item = CrearItemClasificado();

        item.ActualizarPrecio(100m, marcaProveedor: "Rivadavia");

        item.ClasificacionPendiente.Should().BeTrue();
    }

    [Fact]
    public void ActualizarPrecio_ConTextoInvalido_NoTocaLaClasificacion()
    {
        var item = CrearItemClasificado();

        var act = () => item.ActualizarPrecio(120m, "Otra descripción", rubroProveedor: new string('x', 500));

        act.Should().Throw<DomainException>();
        item.ClasificacionPendiente.Should().BeFalse();
        item.DescripcionProveedor.Should().Be("Resma A4");
    }

    [Fact]
    public void ActualizarClasificacionDelProveedor_CambiaElRubro_DejaLaClasificacionPendiente()
    {
        var item = CrearItemClasificado();
        item.ActualizarClasificacionDelProveedor("Papelería", null, null);
        item.RegistrarClasificacionSugerida(4, 9);

        item.ActualizarClasificacionDelProveedor("Librería", null, null);

        item.ClasificacionPendiente.Should().BeTrue();
        item.IdCategoriaSugerida.Should().BeNull();
    }

    [Fact]
    public void ActualizarClasificacionDelProveedor_MismoRubro_ConservaLaClasificacion()
    {
        var item = CrearItemClasificado();
        item.ActualizarClasificacionDelProveedor("Papelería", null, null);
        item.RegistrarClasificacionSugerida(4, 9);

        item.ActualizarClasificacionDelProveedor(" Papelería ", null, null);

        item.ClasificacionPendiente.Should().BeFalse();
        item.IdCategoriaSugerida.Should().Be(4);
    }

    private static CatalogoProveedor CrearItemClasificado()
    {
        var item = CrearItem();
        item.RegistrarClasificacionSugerida(4, 9);
        return item;
    }

    private static CatalogoProveedor CrearItem()
    {
        return new CatalogoProveedor
        {
            IdProveedor = 1,
            CodigoProveedor = "COD-001",
            DescripcionProveedor = "Resma A4",
            CostoReposicion = 100m
        };
    }

    [Fact]
    public void Crear_ConDatosValidos_RecortaYDejaLaClasificacionPendiente()
    {
        // Act
        var item = CatalogoProveedor.Crear(
            3,
            "  COD   001 ",
            "  Cuaderno   Rivadavia  ",
            2500m,
            " 7791234567890 ",
            "  Papelería ",
            "Cuadernos",
            " Rivadavia  ",
            esCargaManual: true);

        // Assert
        item.IdProveedor.Should().Be(3);
        // Código y descripción solo se recortan: los espacios internos se conservan como en ActualizarPrecio.
        item.CodigoProveedor.Should().Be("COD   001");
        item.DescripcionProveedor.Should().Be("Cuaderno   Rivadavia");
        item.CodigoBarras.Should().Be("7791234567890");
        item.CostoReposicion.Should().Be(2500m);
        item.RubroProveedor.Should().Be("Papelería");
        item.CategoriaProveedor.Should().Be("Cuadernos");
        item.MarcaProveedor.Should().Be("Rivadavia");
        item.EsCargaManual.Should().BeTrue();
        item.ClasificacionPendiente.Should().BeTrue();
        item.FechaActualizacion.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Crear_ConEspaciosInternosYReimportacionIgual_ConservaLaClasificacion()
    {
        // Arrange: la planilla trae la descripción con dos espacios; el ítem ya fue clasificado.
        var item = CatalogoProveedor.Crear(1, "A-1", "Lápiz  HB", 10m, null, null, null, null, esCargaManual: false);
        item.RegistrarClasificacionSugerida(5, null);

        // Act: la reimportación trae exactamente el mismo texto.
        item.ActualizarPrecio(12m, "Lápiz  HB");

        // Assert: no es un cambio de origen, la sugerencia sigue vigente (M-74).
        item.ClasificacionPendiente.Should().BeFalse();
        item.IdCategoriaSugerida.Should().Be(5);
    }

    [Fact]
    public void Crear_ConCodigoDeBarrasVacio_LoDejaNulo()
    {
        var item = CatalogoProveedor.Crear(1, "A-1", "Lápiz", 10m, "   ", null, null, null, esCargaManual: false);

        item.CodigoBarras.Should().BeNull();
        item.EsCargaManual.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Crear_ConProveedorInvalido_LanzaArgumentOutOfRangeException(int idProveedor)
    {
        var act = () => CatalogoProveedor.Crear(idProveedor, "A-1", "Lápiz", 10m, null, null, null, null, true);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_ConCodigoVacio_LanzaDomainException(string codigo)
    {
        var act = () => CatalogoProveedor.Crear(1, codigo, "Lápiz", 10m, null, null, null, null, true);

        act.Should().Throw<DomainException>().WithMessage("*código*obligatorio*");
    }

    [Fact]
    public void Crear_ConCodigoMasLargoQueElMaximo_LanzaDomainException()
    {
        var act = () => CatalogoProveedor.Crear(
            1, new string('A', CatalogoProveedor.LongitudMaximaCodigo + 1), "Lápiz", 10m, null, null, null, null, true);

        act.Should().Throw<DomainException>().WithMessage("*supera los 50 caracteres*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_ConDescripcionVacia_LanzaDomainException(string descripcion)
    {
        var act = () => CatalogoProveedor.Crear(1, "A-1", descripcion, 10m, null, null, null, null, true);

        act.Should().Throw<DomainException>().WithMessage("*descripción*obligatoria*");
    }

    [Fact]
    public void Crear_ConDescripcionMasLargaQueElMaximo_LanzaDomainException()
    {
        var act = () => CatalogoProveedor.Crear(
            1, "A-1", new string('D', CatalogoProveedor.LongitudMaximaDescripcion + 1), 10m, null, null, null, null, true);

        act.Should().Throw<DomainException>().WithMessage("*supera los 200 caracteres*");
    }

    [Fact]
    public void Crear_ConCodigoDeBarrasMasLargoQueElMaximo_LanzaDomainException()
    {
        var act = () => CatalogoProveedor.Crear(
            1, "A-1", "Lápiz", 10m, new string('9', CatalogoProveedor.LongitudMaximaCodigoBarras + 1), null, null, null, true);

        act.Should().Throw<DomainException>().WithMessage("*código de barras*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Crear_ConCostoNoPositivo_LanzaArgumentOutOfRangeException(decimal costo)
    {
        var act = () => CatalogoProveedor.Crear(1, "A-1", "Lápiz", costo, null, null, null, null, true);

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*estrictamente positivo*");
    }

    [Fact]
    public void Crear_ConMarcaDelProveedorDemasiadoLarga_LanzaDomainException()
    {
        var act = () => CatalogoProveedor.Crear(
            1, "A-1", "Lápiz", 10m, null, null, null, new string('M', ReglasClasificacion.LongitudMaximaTextoDeProveedor + 1), true);

        act.Should().Throw<DomainException>().WithMessage("*marca del proveedor*");
    }

    [Fact]
    public void ActualizarPrecio_EnItemDeCargaManual_LoAbsorbeYDejaDeSerManual()
    {
        var item = CatalogoProveedor.Crear(1, "A-1", "Lápiz", 10m, null, null, null, null, esCargaManual: true);

        item.ActualizarPrecio(12m);

        item.EsCargaManual.Should().BeFalse();
        item.CostoReposicion.Should().Be(12m);
    }

    [Fact]
    public void ActualizarPrecio_ConPrecioInvalido_ConservaLaMarcaManual()
    {
        var item = CatalogoProveedor.Crear(1, "A-1", "Lápiz", 10m, null, null, null, null, esCargaManual: true);

        var act = () => item.ActualizarPrecio(0m);

        act.Should().Throw<ArgumentOutOfRangeException>();
        item.EsCargaManual.Should().BeTrue();
    }

    [Fact]
    public void DarDeBaja_ConItemVinculadoAUnArticulo_LanzaDomainExceptionYNoLoMarca()
    {
        var item = CrearItem();
        item.AsignarArticulo(new Articulo { Descripcion = "Resma" });

        var act = () => item.DarDeBaja();

        act.Should().Throw<DomainException>().WithMessage("*COD-001*fuente de un artículo*");
        item.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void DarDeBaja_ConItemLibre_LoMarcaComoBorrado()
    {
        var item = CrearItem();

        item.DarDeBaja();

        item.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public void DarDeBaja_ConItemYaBorrado_ConservaLaFechaDeBaja()
    {
        var item = CrearItem();
        item.DarDeBaja();
        var fechaDeBaja = item.DeletedAt;

        item.DarDeBaja();

        item.DeletedAt.Should().Be(fechaDeBaja);
    }

    [Fact]
    public void Editar_ConDatosValidos_ActualizaYConservaElCodigo()
    {
        var item = CrearParaEditar(esCargaManual: true);

        item.Editar("  Resma A4 80g ", 5200m, " 7790001 ", "Autor");

        item.CodigoProveedor.Should().Be("COD-001");
        item.DescripcionProveedor.Should().Be("Resma A4 80g");
        item.CostoReposicion.Should().Be(5200m);
        item.CodigoBarras.Should().Be("7790001");
        item.MarcaProveedor.Should().Be("Autor");
    }

    [Fact]
    public void Editar_ConCodigoDeBarrasYMarcaVacios_LosBorra()
    {
        var item = CrearParaEditar(esCargaManual: true);

        item.Editar("Resma A4", 4500m, "", "  ");

        item.CodigoBarras.Should().BeNull();
        item.MarcaProveedor.Should().BeNull();
    }

    [Theory]
    [InlineData("Resma A4 nueva", "779", "Ledesma", true)]
    [InlineData("Resma A4", "780", "Ledesma", true)]
    [InlineData("Resma A4", "779", "Autor", true)]
    [InlineData("Resma A4", "779", "Ledesma", false)]
    public void Editar_SegunCambieElOrigen_DejaLaClasificacionPendiente(
        string descripcion, string codigoBarras, string marca, bool quedaPendiente)
    {
        var item = CrearParaEditar(esCargaManual: false);
        item.RegistrarClasificacionSugerida(3, 4);

        item.Editar(descripcion, 9999m, codigoBarras, marca);

        item.ClasificacionPendiente.Should().Be(quedaPendiente);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Editar_SoloMueveLaFechaEnItemsDeCargaManual(bool esCargaManual)
    {
        var item = CrearParaEditar(esCargaManual);
        var fechaAnterior = DateTime.UtcNow.AddDays(-40);
        item.FechaActualizacion = fechaAnterior;

        item.Editar("Resma A4", 4800m, "779", "Ledesma");

        (item.FechaActualizacion > fechaAnterior).Should().Be(esCargaManual);
        item.EsCargaManual.Should().Be(esCargaManual);
    }

    [Fact]
    public void Editar_ConDescripcionVacia_LanzaDomainExceptionSinModificarNada()
    {
        var item = CrearParaEditar(esCargaManual: true);

        var act = () => item.Editar("  ", 9999m, "000", "Otra");

        act.Should().Throw<DomainException>();
        item.CostoReposicion.Should().Be(4500m);
        item.CodigoBarras.Should().Be("779");
        item.MarcaProveedor.Should().Be("Ledesma");
    }

    private static CatalogoProveedor CrearParaEditar(bool esCargaManual)
    {
        return CatalogoProveedor.Crear(1, "COD-001", "Resma A4", 4500m, "779", null, null, "Ledesma", esCargaManual);
    }
}
