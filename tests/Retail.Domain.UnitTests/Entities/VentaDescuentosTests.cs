using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

/// <summary>Descuentos de línea y generales en ventas, presupuestos y listas (RF-38).</summary>
public class VentaDescuentosTests
{
    private static readonly DescuentoComercial DiezPorCiento = DescuentoComercial.Crear(TipoDescuentoEnum.Porcentaje, 10m);
    private static readonly DescuentoComercial CienPesos = DescuentoComercial.Crear(TipoDescuentoEnum.Monto, 100m);

    private static Venta NuevaVenta()
    {
        return Venta.Registrar(1, 2, null);
    }

    [Fact]
    public void AgregarItem_ConDescuentoDeLinea_GuardaNetoEImporteDescontado()
    {
        var venta = NuevaVenta();

        venta.AgregarItem(10, 2, 500m, 250m, TratamientoIvaEnum.Gravado21, CienPesos);

        var linea = venta.Detalles.Single();
        linea.MontoDescuento.Should().Be(100m, "el descuento es sobre la línea completa, no por unidad");
        linea.SubtotalItem.Should().Be(900m);
        venta.Subtotal.Should().Be(900m);
        venta.DescuentoItems.Should().Be(100m);
        venta.Total.Should().Be(900m);
    }

    [Fact]
    public void AplicarDescuento_ConDescuentoDeLinea_SeCalculaSobreElSubtotalYaDescontado()
    {
        var venta = NuevaVenta();
        venta.AgregarItem(10, 2, 500m, 250m, TratamientoIvaEnum.Gravado21, CienPesos);

        venta.AplicarDescuento(DiezPorCiento);

        venta.Descuento.Should().Be(90m);
        venta.Total.Should().Be(810m);
    }

    [Fact]
    public void AgregarItem_MismoArticuloYDescuento_SumaYRecalculaElDescuento()
    {
        var venta = NuevaVenta();
        venta.AgregarItem(10, 1, 500m, 250m, TratamientoIvaEnum.Gravado21, DiezPorCiento);

        venta.AgregarItem(10, 1, 500m, 250m, TratamientoIvaEnum.Gravado21, DiezPorCiento);

        venta.Detalles.Single().MontoDescuento.Should().Be(100m);
        venta.Total.Should().Be(900m);
    }

    [Fact]
    public void AgregarItem_MismoArticuloConOtroDescuento_LanzaDomainException()
    {
        var venta = NuevaVenta();
        venta.AgregarItem(10, 1, 500m, 250m, TratamientoIvaEnum.Gravado21, DiezPorCiento);

        var act = () => venta.AgregarItem(10, 1, 500m, 250m, TratamientoIvaEnum.Gravado21);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void ValidarCierre_DescuentoDelCienPorCiento_CierraSinPagos()
    {
        var venta = NuevaVenta();
        venta.AgregarItem(10, 1, 1235m, 500m, TratamientoIvaEnum.Gravado21);
        venta.AplicarDescuento(DescuentoComercial.Crear(TipoDescuentoEnum.Porcentaje, 100m));

        var act = () => venta.ValidarCierre();

        act.Should().NotThrow();
        venta.Total.Should().Be(0m);
    }

    [Fact]
    public void Emitir_ConDescuentosDeLineaYGeneral_GuardaTipoValorEImporte()
    {
        var presupuesto = Presupuesto.Emitir(
            1,
            null,
            null,
            [new RenglonAPresupuestar(10, "Cuaderno", 2, 500m, CienPesos)],
            DiezPorCiento,
            15,
            new DateOnly(2026, 11, 20));

        presupuesto.Subtotal.Should().Be(900m);
        presupuesto.DescuentoItems.Should().Be(100m);
        presupuesto.TipoDescuento.Should().Be(TipoDescuentoEnum.Porcentaje);
        presupuesto.ValorDescuento.Should().Be(10m);
        presupuesto.Descuento.Should().Be(90m);
        presupuesto.Total.Should().Be(810m);
        var linea = presupuesto.Detalles.Single();
        linea.ValorDescuento.Should().Be(100m);
        linea.MontoDescuento.Should().Be(100m);
    }

    [Fact]
    public void Emitir_ArticuloRepetidoConDescuentosDistintos_LanzaDomainException()
    {
        var act = () => Presupuesto.Emitir(
            1,
            null,
            null,
            [new RenglonAPresupuestar(10, "Cuaderno", 1, 500m, CienPesos), new RenglonAPresupuestar(10, "Cuaderno", 1, 500m)],
            null,
            15,
            new DateOnly(2026, 11, 20));

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void CrearLista_ConDescuentos_LosGuardaYLosConservaAlCambiarCantidad()
    {
        var lista = ListaArticulos.Crear("Útiles", 1, [new RenglonAListar(10, 1, CienPesos)], DiezPorCiento);

        lista.CambiarCantidad(10, 5);

        lista.DescuentoComercial.Should().Be(DiezPorCiento);
        lista.Renglones.Single().DescuentoComercial.Should().Be(CienPesos);
    }

    [Fact]
    public void ReemplazarRenglones_ConOtroDescuento_ActualizaElDeLaLinea()
    {
        var lista = ListaArticulos.Crear("Útiles", 1, [new RenglonAListar(10, 1, CienPesos)]);
        var renglon = lista.Renglones.Single();

        lista.ReemplazarRenglones([new RenglonAListar(10, 1, DiezPorCiento)]);
        lista.AplicarDescuento(null);

        lista.Renglones.Single().Should().BeSameAs(renglon);
        renglon.DescuentoComercial.Should().Be(DiezPorCiento);
        lista.DescuentoComercial.Should().BeNull();
    }

    [Fact]
    public void CrearLista_ArticuloRepetidoConDescuentosDistintos_LanzaDomainException()
    {
        var act = () => ListaArticulos.Crear("Útiles", 1, [new RenglonAListar(10, 1, CienPesos), new RenglonAListar(10, 1)]);

        act.Should().Throw<DomainException>();
    }
}
