using System.Globalization;
using FluentAssertions;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Services.Monotributo;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Armado de la serie de "Compras y facturación" (MM-27): agrupación por período, los tres modos de acumulación, los
/// períodos incompletos y los totales. Es una función pura: los importes por día se escriben a mano.
/// </summary>
public class SerieComprasFacturacionTests
{
    private static ImporteDiarioFila Dia(int anio, int mes, int dia, decimal importe)
    {
        return new ImporteDiarioFila(new DateOnly(anio, mes, dia), importe);
    }

    private static FiltroComprasFacturacionDto Filtro(
        DateOnly desde,
        DateOnly hasta,
        AgrupacionTemporalEnum agrupacion = AgrupacionTemporalEnum.Mes,
        ModoAcumulacionEnum modo = ModoAcumulacionEnum.PorPeriodo,
        int mesesVentana = 12,
        decimal umbral = 100m)
    {
        return new FiltroComprasFacturacionDto
        {
            Desde = desde,
            Hasta = hasta,
            Agrupacion = agrupacion,
            Modo = modo,
            MesesVentana = mesesVentana,
            UmbralPorcentaje = umbral
        };
    }

    [Theory]
    [InlineData("2026-10-15", "2026-10-12")]
    [InlineData("2026-10-12", "2026-10-12")]
    [InlineData("2026-06-14", "2026-06-08")]
    public void InicioDelPeriodo_PorSemana_DevuelveElLunes(string dia, string lunes)
    {
        var inicio = SerieComprasFacturacion.InicioDelPeriodo(DateOnly.Parse(dia, CultureInfo.InvariantCulture), AgrupacionTemporalEnum.Semana);

        inicio.Should().Be(DateOnly.Parse(lunes, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void InicioDeConsulta_VentanaMovilDe12_RetrocedeOnceMesesDesdeElDiaUno()
    {
        var filtro = Filtro(new DateOnly(2026, 3, 10), new DateOnly(2026, 6, 30), modo: ModoAcumulacionEnum.VentanaMovil);

        SerieComprasFacturacion.InicioDeConsulta(filtro).Should().Be(new DateOnly(2025, 4, 1));
    }

    [Fact]
    public void InicioDeConsulta_PorPeriodo_EsDesde()
    {
        var filtro = Filtro(new DateOnly(2026, 3, 10), new DateOnly(2026, 6, 30));

        SerieComprasFacturacion.InicioDeConsulta(filtro).Should().Be(new DateOnly(2026, 3, 10));
    }

    [Fact]
    public void Armar_PorPeriodoMensual_SumaLosDiasDeCadaMesYCompletaLosMesesSinDatosConCero()
    {
        var filtro = Filtro(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));
        var facturado = new[] { Dia(2026, 1, 5, 600m), Dia(2026, 1, 20, 400m), Dia(2026, 3, 2, 1_000m) };
        var compras = new[] { Dia(2026, 1, 8, 500m), Dia(2026, 3, 9, 1_200m) };

        var filas = SerieComprasFacturacion.Armar(filtro, facturado, compras, []);

        filas.Select(f => f.InicioPeriodo).Should().Equal(new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1));
        filas[0].Facturado.Should().Be(1_000m);
        filas[0].ComprasFacturadas.Should().Be(500m);
        filas[0].RelacionPorcentual.Should().Be(50m);
        filas[0].Estado.Should().Be(EstadoRelacionComprasEnum.Ok);
        filas[1].Estado.Should().Be(EstadoRelacionComprasEnum.SinMovimiento, "febrero no tiene ni compras ni facturación");
        filas[2].RelacionPorcentual.Should().Be(120m);
        filas[2].Estado.Should().Be(EstadoRelacionComprasEnum.SuperaUmbral);
    }

    [Fact]
    public void Armar_Acumulado_CadaMesSumaLosAnterioresYCompensaLaCompraDeTemporada()
    {
        // Febrero: compra de temporada (6.000 contra 2.500). Marzo: se vende lo comprado.
        var filtro = Filtro(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), modo: ModoAcumulacionEnum.Acumulado);
        var facturado = new[] { Dia(2026, 1, 10, 2_000m), Dia(2026, 2, 10, 2_500m), Dia(2026, 3, 10, 7_500m) };
        var compras = new[] { Dia(2026, 1, 10, 1_200m), Dia(2026, 2, 10, 6_000m), Dia(2026, 3, 10, 2_000m) };

        var filas = SerieComprasFacturacion.Armar(filtro, facturado, compras, []);

        filas.Select(f => f.Facturado).Should().Equal(2_000m, 4_500m, 12_000m);
        filas.Select(f => f.ComprasFacturadas).Should().Equal(1_200m, 7_200m, 9_200m);
        filas[1].Estado.Should().Be(EstadoRelacionComprasEnum.SuperaUmbral);
        filas[2].Estado.Should().Be(EstadoRelacionComprasEnum.Ok, "en el acumulado la compra de febrero ya se vendió");
    }

    [Fact]
    public void Armar_VentanaMovilDe3_CadaMesSumaLosTresUltimosUsandoLaHistoriaPrevia()
    {
        // Se muestra solo marzo y abril, pero marzo necesita enero y febrero para su ventana.
        var filtro = Filtro(new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 30), modo: ModoAcumulacionEnum.VentanaMovil, mesesVentana: 3);
        var facturado = new[] { Dia(2026, 1, 10, 2_000m), Dia(2026, 2, 10, 2_500m), Dia(2026, 3, 10, 7_500m), Dia(2026, 4, 10, 3_000m) };
        var compras = new[] { Dia(2026, 1, 10, 1_200m), Dia(2026, 2, 10, 6_000m), Dia(2026, 3, 10, 2_000m), Dia(2026, 4, 10, 1_800m) };

        var filas = SerieComprasFacturacion.Armar(filtro, facturado, compras, []);

        filas.Should().HaveCount(2);
        filas[0].InicioPeriodo.Should().Be(new DateOnly(2026, 3, 1));
        filas[0].Facturado.Should().Be(12_000m);
        filas[0].ComprasFacturadas.Should().Be(9_200m);
        filas[1].Facturado.Should().Be(13_000m, "abril suma febrero, marzo y abril");
        filas[1].ComprasFacturadas.Should().Be(9_800m);
        filas.Should().OnlyContain(f => !f.Parcial, "los dos meses están completos");
    }

    [Fact]
    public void Armar_ConElUltimoMesIncompleto_LoMarcaParcial()
    {
        var filtro = Filtro(new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 15));

        var filas = SerieComprasFacturacion.Armar(filtro, [], [], []);

        filas.Select(f => f.Parcial).Should().Equal(false, true);
    }

    [Fact]
    public void Armar_PorSemanaConDesdeEnMiercoles_LaPrimeraSemanaEmpiezaElLunesYEsParcial()
    {
        var filtro = Filtro(new DateOnly(2026, 6, 3), new DateOnly(2026, 6, 14), AgrupacionTemporalEnum.Semana);
        var facturado = new[] { Dia(2026, 6, 3, 100m), Dia(2026, 6, 9, 200m) };

        var filas = SerieComprasFacturacion.Armar(filtro, facturado, [], []);

        filas.Select(f => f.InicioPeriodo).Should().Equal(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 8));
        filas.Select(f => f.Parcial).Should().Equal(true, false);
        filas.Select(f => f.Facturado).Should().Equal(100m, 200m);
    }

    [Fact]
    public void Armar_ComprasSinFacturacion_NoTieneRelacionYEsLaAlertaMasFuerte()
    {
        var filtro = Filtro(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        var filas = SerieComprasFacturacion.Armar(filtro, [], [Dia(2026, 1, 15, 800m)], []);

        filas.Single().RelacionPorcentual.Should().BeNull();
        filas.Single().Estado.Should().Be(EstadoRelacionComprasEnum.SinFacturacion);
    }

    [Fact]
    public void Armar_ConRemitos_LosMuestraAparteSinSumarlosALasComprasFacturadas()
    {
        var filtro = Filtro(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        var filas = SerieComprasFacturacion.Armar(filtro, [Dia(2026, 1, 5, 1_000m)], [Dia(2026, 1, 6, 400m)], [Dia(2026, 1, 7, 900m)]);

        filas.Single().ComprasFacturadas.Should().Be(400m);
        filas.Single().Remitos.Should().Be(900m);
        filas.Single().Estado.Should().Be(EstadoRelacionComprasEnum.Ok, "los remitos no cuentan para la relación");
    }

    [Fact]
    public void Armar_ConUmbralDe50_MarcaLosMesesQueLoSuperan()
    {
        var filtro = Filtro(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), umbral: 50m);

        var filas = SerieComprasFacturacion.Armar(filtro, [Dia(2026, 1, 5, 1_000m)], [Dia(2026, 1, 6, 600m)], []);

        filas.Single().Estado.Should().Be(EstadoRelacionComprasEnum.SuperaUmbral);
    }

    [Fact]
    public void TotalDelPeriodo_ConHistoriaPreviaDeLaVentana_SoloSumaDesdeHasta()
    {
        var filtro = Filtro(new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 30), modo: ModoAcumulacionEnum.VentanaMovil, mesesVentana: 3);

        var total = SerieComprasFacturacion.TotalDelPeriodo(filtro, [Dia(2026, 1, 10, 2_000m), Dia(2026, 3, 10, 7_500m), Dia(2026, 4, 30, 0.005m)]);

        total.Should().Be(7_500.01m, "enero queda afuera y la suma se redondea a centavos");
    }
}
