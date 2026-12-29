using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class LiquidacionCuentaCorrienteTests
{
    private static readonly DateTime Ahora = new(2026, 12, 29, 15, 0, 0, DateTimeKind.Utc);

    private static ArticuloALiquidar Articulo(
        int id = 1,
        int cantidad = 1,
        decimal precio = 1000m,
        decimal? hoy = 1200m,
        DescuentoComercial? descuento = null)
    {
        decimal bruto = cantidad * precio;
        return new ArticuloALiquidar(
            id, $"Artículo {id}", cantidad, precio, descuento, bruto - (descuento?.CalcularSobre(bruto) ?? 0m), hoy,
            TratamientoIvaEnum.Gravado21);
    }

    private static VentaALiquidar Venta(
        int id = 1,
        DescuentoComercial? general = null,
        bool tieneComprobante = false,
        decimal? enCuenta = null,
        params ArticuloALiquidar[] articulos)
    {
        articulos = articulos.Length == 0 ? [Articulo()] : articulos;
        decimal subtotal = articulos.Sum(a => a.ImporteOriginal);
        decimal montoGeneral = general?.CalcularSobre(subtotal) ?? 0m;
        decimal total = subtotal - montoGeneral;
        return new VentaALiquidar(id, Ahora.AddDays(-id), total, enCuenta ?? total, general, montoGeneral, tieneComprobante, articulos);
    }

    private static LiquidacionCuentaCorriente Liquidar(
        ModoPrecioLiquidacionEnum modo, decimal aCuenta = 0m, params VentaALiquidar[] ventas)
    {
        return LiquidacionCuentaCorriente.Registrar(5, 6, 7, modo, ventas, aCuenta, Ahora);
    }

    [Fact]
    public void Registrar_PreciosActualizados_CobraLosPreciosDeHoyYConservaLosOriginales()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Actualizado, 0m, Venta(1), Venta(2, articulos: Articulo(2, 3, 100m, 150m)));

        liquidacion.TotalOriginal.Should().Be(1300m);
        liquidacion.Total.Should().Be(1650m);
        liquidacion.TotalFacturable.Should().Be(1650m);
        liquidacion.Ajuste.Should().Be(350m);
        liquidacion.Renglones.Should().Contain(r => r.IdArticulo == 2 && r.PrecioOriginal == 100m && r.PrecioAplicado == 150m);
    }

    [Fact]
    public void Registrar_PreciosOriginales_CobraLoCargadoEnLaCuenta()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Original, 0m, Venta());

        liquidacion.Total.Should().Be(1000m);
        liquidacion.Ajuste.Should().Be(0m);
        liquidacion.ModoPrecio.Should().Be(ModoPrecioLiquidacionEnum.Original);
    }

    [Fact]
    public void Registrar_PrecioDeHoyMenor_ElAjusteEsNegativo()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Actualizado, 0m, Venta(articulos: Articulo(hoy: 800m)));

        liquidacion.Ajuste.Should().Be(-200m);
    }

    [Fact]
    public void Registrar_ArticuloDadoDeBaja_MantieneSuPrecioOriginal()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Actualizado, 0m, Venta(articulos: Articulo(hoy: null)));

        liquidacion.Total.Should().Be(1000m);
    }

    [Fact]
    public void Registrar_ActualizarNoCambiaElTotal_QuedaRegistradaComoOriginal()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Actualizado, 0m, Venta(articulos: Articulo(hoy: 1000m)));

        liquidacion.ModoPrecio.Should().Be(ModoPrecioLiquidacionEnum.Original);
    }

    [Fact]
    public void Registrar_DescuentoPorcentualYFijo_RecalculaElPorcentajeYMantieneElImporteFijo()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Actualizado, 0m, Venta(articulos:
        [
            Articulo(1, descuento: DescuentoComercial.Crear(TipoDescuentoEnum.Porcentaje, 10m)),
            Articulo(2, descuento: DescuentoComercial.Crear(TipoDescuentoEnum.Monto, 100m))
        ]));

        liquidacion.Renglones.Select(r => r.Importe).Should().Equal(1080m, 1100m);
        liquidacion.Renglones.Select(r => r.Bonificacion).Should().Equal(120m, 100m);
    }

    [Fact]
    public void Registrar_DescuentoGeneralQueNoDivideExacto_LaSumaDeRenglonesEsElTotalDeLaVenta()
    {
        var venta = Venta(general: DescuentoComercial.Crear(TipoDescuentoEnum.Monto, 100m), articulos:
            [Articulo(1, precio: 100m), Articulo(2, precio: 100m), Articulo(3, precio: 100m)]);

        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Original, 0m, venta);

        liquidacion.Renglones.Select(r => r.Bonificacion).Should().BeEquivalentTo([33.34m, 33.33m, 33.33m]);
        liquidacion.TotalFacturable.Should().Be(200m);
        liquidacion.Total.Should().Be(venta.Total);
    }

    [Fact]
    public void Registrar_DescuentoGeneralDeUnaVenta_NoAlcanzaALasOtras()
    {
        var liquidacion = Liquidar(
            ModoPrecioLiquidacionEnum.Original, 0m, Venta(1, DescuentoComercial.Crear(TipoDescuentoEnum.Porcentaje, 50m)), Venta(2));

        liquidacion.Renglones.Single(r => r.IdVenta == 1).Importe.Should().Be(500m);
        liquidacion.Renglones.Single(r => r.IdVenta == 2).Importe.Should().Be(1000m);
    }

    [Fact]
    public void Registrar_VentaYaFacturadaOConPagoMixto_SeCobraASuImporteOriginalYFueraDeLaFactura()
    {
        var liquidacion = Liquidar(
            ModoPrecioLiquidacionEnum.Actualizado, 0m, Venta(1), Venta(2, tieneComprobante: true), Venta(3, enCuenta: 400m));

        liquidacion.TotalOriginal.Should().Be(2400m);
        liquidacion.Total.Should().Be(2600m);
        liquidacion.TotalFacturable.Should().Be(1200m);
        liquidacion.Ventas.Where(v => v.SoloCobro).Select(v => v.ImporteLiquidado).Should().BeEquivalentTo([1000m, 400m]);
        liquidacion.Renglones.Should().OnlyContain(r => r.IdVenta == 1);
    }

    [Theory]
    [InlineData(0, 0, 1200)]
    [InlineData(300, 300, 900)]
    [InlineData(5000, 1200, 0)]
    public void Registrar_ConPagosACuenta_LosAplicaHastaCubrirElTotal(decimal disponible, decimal aplicado, decimal aCobrar)
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Actualizado, disponible, Venta());

        liquidacion.ACuentaAplicado.Should().Be(aplicado);
        liquidacion.ImporteACobrar.Should().Be(aCobrar);
    }

    [Fact]
    public void Registrar_SinVentasRepetidasOSinModo_RechazaLaOperacion()
    {
        var sinVentas = () => Liquidar(ModoPrecioLiquidacionEnum.Original);
        var repetida = () => Liquidar(ModoPrecioLiquidacionEnum.Original, 0m, Venta(1), Venta(1));
        var sinModo = () => Liquidar(0, 0m, Venta());

        sinVentas.Should().Throw<DomainException>().WithMessage("*al menos una venta*");
        repetida.Should().Throw<DomainException>().WithMessage("*dos veces*");
        sinModo.Should().Throw<DomainException>().WithMessage("*Elija*");
    }

    [Fact]
    public void AsociarCobranza_DeOtroImporte_RechazaLaOperacion()
    {
        var liquidacion = Liquidar(ModoPrecioLiquidacionEnum.Original, 0m, Venta());

        var accion = () => liquidacion.AsociarCobranza(new CobranzaCliente { IdCliente = 5, Monto = 999m });

        accion.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData(1000, 1000, 0)]
    [InlineData(1000, 700, 300)]
    [InlineData(1000, 1500, 0)]
    public void CalcularACuenta_SeDeduceDeLoPendienteYDelSaldo(decimal pendiente, decimal saldo, decimal esperado)
    {
        ReglasLiquidacion.CalcularACuenta(pendiente, saldo).Should().Be(esperado);
    }
}
