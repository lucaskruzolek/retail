using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.UnitTests.TestData;
using Xunit;

namespace Retail.Domain.UnitTests.Common;

/// <summary>
/// Reglas puras del monotributo contra la escala sintética: categoría n tiene ingresos 100·n, superficie 10·n,
/// energía 1.000·n y alquileres 50·n (A = 1 ... K = 11).
/// </summary>
public class ReglasMonotributoTests
{
    private static readonly EscalaMonotributo Escala = EscalasMonotributoDePrueba.Sintetica();

    // Valores que caben en la categoría A para los parámetros que no se están probando.
    private const decimal IngresosA = 1m;
    private const decimal SuperficieA = 1m;
    private const decimal EnergiaA = 1m;
    private const decimal AlquileresA = 1m;

    [Fact]
    public void DeterminarCategoria_ConTodoEnLaCategoriaA_DevuelveAConIngresosComoLimitante()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, IngresosA, SuperficieA, EnergiaA, AlquileresA);

        resultado.Letra.Should().Be('A');
        resultado.Excluido.Should().BeFalse();
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Ingresos);
    }

    [Fact]
    public void DeterminarCategoria_ConIngresosQueExigenLaC_LimitaIngresos()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 250m, SuperficieA, EnergiaA, AlquileresA);

        resultado.Letra.Should().Be('C');
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Ingresos);
    }

    [Fact]
    public void DeterminarCategoria_ConSuperficieQueExigeLaD_LimitaSuperficie()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 150m, 35m, EnergiaA, AlquileresA);

        resultado.Letra.Should().Be('D');
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Superficie);
    }

    [Fact]
    public void DeterminarCategoria_ConEnergiaQueExigeLaF_LimitaEnergia()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 150m, 15m, 5_500m, AlquileresA);

        resultado.Letra.Should().Be('F');
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Energia);
    }

    [Fact]
    public void DeterminarCategoria_ConAlquileresQueExigenLaH_LimitaAlquileres()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 150m, 15m, 1_500m, 380m);

        resultado.Letra.Should().Be('H');
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Alquileres);
    }

    [Fact]
    public void DeterminarCategoria_ConDosParametrosEnLaMismaCategoria_DesempataPorElOrdenDelEnum()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 250m, 25m, EnergiaA, AlquileresA);

        resultado.Letra.Should().Be('C');
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Ingresos);
    }

    [Fact]
    public void DeterminarCategoria_ConEnergiaYAlquileresEmpatados_ElijeEnergia()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, IngresosA, SuperficieA, 2_500m, 120m);

        resultado.Letra.Should().Be('C');
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Energia);
    }

    [Fact]
    public void DeterminarCategoria_ConUnValorIgualAlTope_EntraEnEsaCategoria()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 300m, SuperficieA, EnergiaA, AlquileresA);

        resultado.Letra.Should().Be('C');
    }

    [Fact]
    public void DeterminarCategoria_ConUnPesoMasQueElTope_SubeALaCategoriaSiguiente()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 300.01m, SuperficieA, EnergiaA, AlquileresA);

        resultado.Letra.Should().Be('D');
    }

    [Fact]
    public void DeterminarCategoria_ConTodosLosParametrosIgualesALosDeLaK_NoEstaExcluido()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 1_100m, 110m, 11_000m, 550m);

        resultado.Letra.Should().Be('K');
        resultado.Excluido.Should().BeFalse();
    }

    [Fact]
    public void DeterminarCategoria_ConIngresosSobreElTopeDeLaK_EstaExcluidoPorIngresos()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, 1_100.01m, SuperficieA, EnergiaA, AlquileresA);

        resultado.Excluido.Should().BeTrue();
        resultado.Letra.Should().BeNull();
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Ingresos);
    }

    [Fact]
    public void DeterminarCategoria_ConSuperficieSobreLaDeLaK_EstaExcluidoPorSuperficie()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, IngresosA, 110.01m, EnergiaA, AlquileresA);

        resultado.Excluido.Should().BeTrue();
        resultado.Letra.Should().BeNull();
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Superficie);
    }

    [Fact]
    public void DeterminarCategoria_ConEnergiaSobreLaDeLaK_EstaExcluidoPorEnergia()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, IngresosA, SuperficieA, 11_000.01m, AlquileresA);

        resultado.Excluido.Should().BeTrue();
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Energia);
    }

    [Fact]
    public void DeterminarCategoria_ConAlquileresSobreLosDeLaK_EstaExcluidoPorAlquileres()
    {
        var resultado = ReglasMonotributo.DeterminarCategoria(Escala, IngresosA, SuperficieA, EnergiaA, 550.01m);

        resultado.Excluido.Should().BeTrue();
        resultado.ParametroLimitante.Should().Be(ParametroMonotributoEnum.Alquileres);
    }

    [Fact]
    public void DeterminarCategoria_ConUnParametroNegativo_LanzaDomainException()
    {
        var accion = () => ReglasMonotributo.DeterminarCategoria(Escala, -1m, SuperficieA, EnergiaA, AlquileresA);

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
}
