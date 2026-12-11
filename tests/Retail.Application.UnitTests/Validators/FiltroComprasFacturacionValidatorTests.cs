using FluentAssertions;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Monotributo;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>Parámetros de "Compras y facturación" (MM-27). Hoy es el 15/10/2026 (hora argentina).</summary>
public class FiltroComprasFacturacionValidatorTests
{
    private readonly FiltroComprasFacturacionValidator _sut = new(RelojDePrueba.EnQuinceDeOctubre());

    private static FiltroComprasFacturacionDto Filtro(
        DateOnly? desde = null,
        DateOnly? hasta = null,
        AgrupacionTemporalEnum agrupacion = AgrupacionTemporalEnum.Mes,
        ModoAcumulacionEnum modo = ModoAcumulacionEnum.PorPeriodo,
        int mesesVentana = 12,
        decimal umbral = 100m)
    {
        return new FiltroComprasFacturacionDto
        {
            Desde = desde ?? new DateOnly(2025, 11, 1),
            Hasta = hasta ?? new DateOnly(2026, 10, 15),
            Agrupacion = agrupacion,
            Modo = modo,
            MesesVentana = mesesVentana,
            UmbralPorcentaje = umbral
        };
    }

    [Fact]
    public void Validate_ValoresPorDefecto_EsValido()
    {
        _sut.Validate(Filtro()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_HastaFuturo_EsInvalido()
    {
        _sut.Validate(Filtro(hasta: new DateOnly(2026, 10, 16))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_PeriodoDeMasDeCincoAnios_EsInvalido()
    {
        _sut.Validate(Filtro(desde: new DateOnly(2021, 10, 15))).IsValid.Should().BeFalse();
        _sut.Validate(Filtro(desde: new DateOnly(2021, 10, 16))).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_PorDiaConMasDe366Dias_EsInvalido()
    {
        var filtro = Filtro(desde: new DateOnly(2025, 10, 14), agrupacion: AgrupacionTemporalEnum.Dia);

        _sut.Validate(filtro).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(AgrupacionTemporalEnum.Dia)]
    [InlineData(AgrupacionTemporalEnum.Semana)]
    public void Validate_VentanaMovilSinAgruparPorMes_EsInvalido(AgrupacionTemporalEnum agrupacion)
    {
        var filtro = Filtro(desde: new DateOnly(2026, 1, 1), agrupacion: agrupacion, modo: ModoAcumulacionEnum.VentanaMovil);

        _sut.Validate(filtro).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    public void Validate_MesesDeLaVentanaMovil_EntreDosYDoce(int meses, bool esperado)
    {
        var filtro = Filtro(modo: ModoAcumulacionEnum.VentanaMovil, mesesVentana: meses);

        _sut.Validate(filtro).IsValid.Should().Be(esperado);
    }

    [Fact]
    public void Validate_MesesFueraDeRangoSinVentanaMovil_SeIgnoran()
    {
        _sut.Validate(Filtro(mesesVentana: 0)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0.99, false)]
    [InlineData(1, true)]
    [InlineData(500, true)]
    [InlineData(500.01, false)]
    public void Validate_Umbral_EntreUnoYQuinientos(double umbral, bool esperado)
    {
        _sut.Validate(Filtro(umbral: (decimal)umbral)).IsValid.Should().Be(esperado);
    }
}
