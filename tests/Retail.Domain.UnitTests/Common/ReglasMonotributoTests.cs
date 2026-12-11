using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.UnitTests.TestData;
using Xunit;

namespace Retail.Domain.UnitTests.Common;

/// <summary>
/// Reglas puras del monotributo contra la escala sintética: la categoría n tiene un tope de ingresos de 100·n
/// (A = 1 ... K = 11).
/// </summary>
public class ReglasMonotributoTests
{
    private static readonly EscalaMonotributo Escala = EscalasMonotributoDePrueba.Sintetica();

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    public void DeterminarCategoria_ConIngresosDentroDelTopeDeA_DevuelveA(int ingresos)
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, ingresos);

        resultado.Letra.Should().Be('A');
        resultado.Excluido.Should().BeFalse();
    }

    [Fact]
    public void DeterminarCategoria_ConIngresosQueExigenLaC_DevuelveC()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 250m);

        resultado.Letra.Should().Be('C');
    }

    [Fact]
    public void DeterminarCategoria_ConUnValorIgualAlTope_EntraEnEsaCategoria()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 300m);

        resultado.Letra.Should().Be('C');
    }

    [Fact]
    public void DeterminarCategoria_ConUnCentavoMasQueElTope_SubeALaCategoriaSiguiente()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 300.01m);

        resultado.Letra.Should().Be('D');
    }

    [Fact]
    public void DeterminarCategoria_ConIngresosIgualesAlTopeDeLaK_NoEstaExcluido()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 1_100m);

        resultado.Letra.Should().Be('K');
        resultado.Excluido.Should().BeFalse();
    }

    [Fact]
    public void DeterminarCategoria_ConIngresosSobreElTopeDeLaK_EstaExcluido()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 1_100.01m);

        resultado.Excluido.Should().BeTrue();
        resultado.Letra.Should().BeNull();
    }

    [Fact]
    public void DeterminarCategoria_ConIngresosNegativos_LanzaDomainException()
    {
        var accion = () => ReglasMonotributo.DeterminarCategoria(Escala, -1m);

        accion.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData("2026-12-31", "2026-12-31")]
    [InlineData("2027-01-01", "2027-06-30")]
    [InlineData("2027-06-30", "2027-06-30")]
    [InlineData("2027-07-01", "2027-12-31")]
    [InlineData("2027-02-15", "2027-06-30")]
    [InlineData("2027-11-20", "2027-12-31")]
    public void ProximaRecategorizacion_SegunLaFecha_DevuelveElCierreDelSemestreEnCurso(string hoy, string esperado)
    {
        var resultado = ReglasMonotributo.ProximaRecategorizacion(DateOnly.Parse(hoy, System.Globalization.CultureInfo.InvariantCulture));

        resultado.Should().Be(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void PeriodoEvaluado_ConCierreDeJunio_AbarcaDeJulioAJunio()
    {
        var (desde, hasta) = ReglasMonotributo.PeriodoEvaluado(new DateOnly(2027, 6, 30));

        desde.Should().Be(new DateOnly(2026, 7, 1));
        hasta.Should().Be(new DateOnly(2027, 6, 30));
    }

    [Fact]
    public void PeriodoEvaluado_ConCierreDeDiciembre_AbarcaDeEneroADiciembre()
    {
        var (desde, hasta) = ReglasMonotributo.PeriodoEvaluado(new DateOnly(2026, 12, 31));

        desde.Should().Be(new DateOnly(2026, 1, 1));
        hasta.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public void PeriodoEvaluado_ConUnaFechaQueNoEsCierre_LanzaDomainException()
    {
        var accion = () => ReglasMonotributo.PeriodoEvaluado(new DateOnly(2027, 5, 31));

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void VencimientoTramite_ConCierreDeJunio_EsElCincoDeAgostoDelMismoAnio()
    {
        ReglasMonotributo.VencimientoTramite(new DateOnly(2027, 6, 30)).Should().Be(new DateOnly(2027, 8, 5));
    }

    [Fact]
    public void VencimientoTramite_ConCierreDeDiciembre_EsElCincoDeFebreroDelAnioSiguiente()
    {
        ReglasMonotributo.VencimientoTramite(new DateOnly(2026, 12, 31)).Should().Be(new DateOnly(2027, 2, 5));
    }

    [Fact]
    public void VencimientoTramite_ConUnaFechaQueNoEsCierre_LanzaDomainException()
    {
        var accion = () => ReglasMonotributo.VencimientoTramite(new DateOnly(2027, 7, 1));

        accion.Should().Throw<DomainException>();
    }

    // Tope declarado 1.000 y máximo 2.000: 80 % = 800, 100 % = 1.000, 90 % del máximo = 1.800.
    [Theory]
    [InlineData(0, NivelAlertaMonotributoEnum.Ok)]
    [InlineData(799.90, NivelAlertaMonotributoEnum.Ok)]
    [InlineData(800, NivelAlertaMonotributoEnum.Atencion)]
    [InlineData(1_000, NivelAlertaMonotributoEnum.Atencion)]
    [InlineData(1_000.10, NivelAlertaMonotributoEnum.SuperaCategoria)]
    [InlineData(1_800, NivelAlertaMonotributoEnum.SuperaCategoria)]
    [InlineData(1_800.01, NivelAlertaMonotributoEnum.RiesgoExclusion)]
    [InlineData(2_000, NivelAlertaMonotributoEnum.RiesgoExclusion)]
    [InlineData(2_000.01, NivelAlertaMonotributoEnum.Excluido)]
    public void NivelAlerta_SegunLosIngresos_AsignaElNivelDeMayorGravedad(double ingresos, NivelAlertaMonotributoEnum esperado)
    {
        var nivel = ReglasMonotributo.NivelAlerta((decimal)ingresos, 1_000m, 2_000m);

        nivel.Should().Be(esperado);
    }

    [Fact]
    public void NivelAlerta_ConLaCategoriaDeclaradaIgualALaMaxima_PrevalecenLosNivelesDeExclusion()
    {
        var nivel = ReglasMonotributo.NivelAlerta(950m, 1_000m, 1_000m);

        nivel.Should().Be(NivelAlertaMonotributoEnum.RiesgoExclusion);
    }

    // ---------- Relación entre compras y facturado (MM-27) ----------

    [Theory]
    [InlineData(1_000, 600, 100, EstadoRelacionComprasEnum.Ok)]
    [InlineData(1_000, 1_000, 100, EstadoRelacionComprasEnum.Ok)]
    [InlineData(1_000, 1_000.01, 100, EstadoRelacionComprasEnum.SuperaUmbral)]
    [InlineData(1_000, 700, 70, EstadoRelacionComprasEnum.Ok)]
    [InlineData(1_000, 701, 70, EstadoRelacionComprasEnum.SuperaUmbral)]
    [InlineData(0, 0, 100, EstadoRelacionComprasEnum.SinMovimiento)]
    [InlineData(0, 1, 100, EstadoRelacionComprasEnum.SinFacturacion)]
    [InlineData(-50, 1, 100, EstadoRelacionComprasEnum.SinFacturacion)]
    public void EvaluarRelacionCompras_SegunComprasYUmbral_DevuelveElEstado(
        double facturado, double compras, double umbral, EstadoRelacionComprasEnum esperado)
    {
        var estado = ReglasMonotributo.EvaluarRelacionCompras((decimal)facturado, (decimal)compras, (decimal)umbral);

        estado.Should().Be(esperado);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void EvaluarRelacionCompras_UmbralNoPositivo_LanzaDomainException(int umbral)
    {
        var accion = () => ReglasMonotributo.EvaluarRelacionCompras(1_000m, 500m, umbral);

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void EvaluarRelacionCompras_ComprasNegativas_LanzaDomainException()
    {
        var accion = () => ReglasMonotributo.EvaluarRelacionCompras(1_000m, -1m, 100m);

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void RelacionCompras_ConFacturacion_DevuelveElPorcentaje()
    {
        ReglasMonotributo.RelacionCompras(2_000m, 500m).Should().Be(25m);
    }

    [Fact]
    public void RelacionCompras_SinFacturacion_EsNula()
    {
        ReglasMonotributo.RelacionCompras(0m, 500m).Should().BeNull();
    }
}
