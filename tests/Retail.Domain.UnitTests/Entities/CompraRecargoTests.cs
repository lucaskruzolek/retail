using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

/// <summary>
/// El recargo del proveedor se suma al total de una factura y se ignora en un remito.
/// </summary>
public class CompraRecargoTests
{
    private const int IdProveedor = 1;
    private const int IdUsuario = 2;

    [Fact]
    public void AgregarDetalle_FacturaConRecargo_SumaElRecargoAlTotal()
    {
        var compra = Registrar(Compra.TipoFactura, recargoPorcentaje: 10m);

        compra.AgregarDetalle(idArticulo: 1, cantidad: 2, costoUnitario: 500m);

        compra.Subtotal.Should().Be(1000m);
        compra.RecargoPorcentaje.Should().Be(10m);
        compra.RecargoMonto.Should().Be(100m);
        compra.Total.Should().Be(1100m);
    }

    [Fact]
    public void AgregarDetalle_RemitoConRecargo_NoLoAplica()
    {
        var compra = Registrar(Compra.TipoRemito, recargoPorcentaje: 10m);

        compra.AgregarDetalle(idArticulo: 1, cantidad: 2, costoUnitario: 500m);

        compra.RecargoPorcentaje.Should().Be(0m);
        compra.RecargoMonto.Should().Be(0m);
        compra.Total.Should().Be(1000m);
    }

    [Fact]
    public void AgregarDetalle_FacturaSinRecargo_TotalIgualAlSubtotal()
    {
        var compra = Registrar(Compra.TipoFactura, recargoPorcentaje: 0m);

        compra.AgregarDetalle(idArticulo: 1, cantidad: 3, costoUnitario: 100m);

        compra.RecargoMonto.Should().Be(0m);
        compra.Total.Should().Be(compra.Subtotal);
    }

    [Fact]
    public void AgregarDetalle_VariosRenglones_RecalculaElRecargoSobreElSubtotalAcumulado()
    {
        var compra = Registrar(Compra.TipoFactura, recargoPorcentaje: 5m);

        compra.AgregarDetalle(idArticulo: 1, cantidad: 1, costoUnitario: 100m);
        compra.AgregarDetalle(idArticulo: 2, cantidad: 1, costoUnitario: 300m);

        compra.Subtotal.Should().Be(400m);
        compra.RecargoMonto.Should().Be(20m);
        compra.Total.Should().Be(420m);
    }

    [Fact]
    public void AgregarDetalle_RecargoConCentavos_RedondeaElMontoADosDecimales()
    {
        var compra = Registrar(Compra.TipoFactura, recargoPorcentaje: 3m);

        compra.AgregarDetalle(idArticulo: 1, cantidad: 1, costoUnitario: 10.50m);

        // 10.50 × 3 % = 0.315 → 0.32 (el punto medio se aleja del cero).
        compra.RecargoMonto.Should().Be(0.32m);
        compra.Total.Should().Be(10.82m);
    }

    [Fact]
    public void Registrar_FacturaSinIndicarRecargo_QuedaSinRecargo()
    {
        var compra = Compra.Registrar(IdProveedor, IdUsuario, Compra.TipoFactura, "0001-00000001", DateTime.UtcNow.AddDays(-1));

        compra.RecargoPorcentaje.Should().Be(0m);
    }

    [Theory]
    [InlineData("FACTURA", -1)]
    [InlineData("FACTURA", 101)]
    [InlineData("REMITO", 101)]
    public void Registrar_RecargoFueraDeRango_LanzaDomainException(string tipoComprobante, double porcentaje)
    {
        var act = () => Registrar(tipoComprobante, (decimal)porcentaje);

        act.Should().Throw<DomainException>().WithMessage("*entre 0 y 100*");
    }

    private static Compra Registrar(string tipoComprobante, decimal recargoPorcentaje) =>
        Compra.Registrar(
            IdProveedor,
            IdUsuario,
            tipoComprobante,
            "0001-00000001",
            DateTime.UtcNow.AddDays(-1),
            recargoPorcentaje: recargoPorcentaje);
}
