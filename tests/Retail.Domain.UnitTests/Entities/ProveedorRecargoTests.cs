using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

/// <summary>
/// Recargo porcentual que un proveedor suma al total de sus facturas.
/// </summary>
public class ProveedorRecargoTests
{
    private const string Cuit = "20-11111111-2";

    [Fact]
    public void Crear_SinRecargo_QuedaEnCero()
    {
        var proveedor = Proveedor.Crear("Distribuidora Test", Cuit);

        proveedor.RecargoFacturaPorcentaje.Should().Be(0m);
    }

    [Fact]
    public void Crear_ConRecargo_LoConserva()
    {
        var proveedor = Proveedor.Crear("Distribuidora Test", Cuit, recargoFacturaPorcentaje: 5m);

        proveedor.RecargoFacturaPorcentaje.Should().Be(5m);
    }

    [Fact]
    public void ActualizarDatos_NuevoRecargo_ReemplazaElAnterior()
    {
        var proveedor = Proveedor.Crear("Distribuidora Test", Cuit, recargoFacturaPorcentaje: 5m);

        proveedor.ActualizarDatos("Distribuidora Test", Cuit, recargoFacturaPorcentaje: 7.5m);

        proveedor.RecargoFacturaPorcentaje.Should().Be(7.5m);
    }

    [Fact]
    public void Crear_RecargoConMasDeDosDecimales_LoRedondeaADosDecimales()
    {
        var proveedor = Proveedor.Crear("Distribuidora Test", Cuit, recargoFacturaPorcentaje: 3.456m);

        proveedor.RecargoFacturaPorcentaje.Should().Be(3.46m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Crear_RecargoEnLosExtremos_EsValido(double porcentaje)
    {
        var proveedor = Proveedor.Crear("Distribuidora Test", Cuit, recargoFacturaPorcentaje: (decimal)porcentaje);

        proveedor.RecargoFacturaPorcentaje.Should().Be((decimal)porcentaje);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(-5)]
    [InlineData(100.01)]
    [InlineData(250)]
    public void Crear_RecargoFueraDeRango_LanzaDomainException(double porcentaje)
    {
        var act = () => Proveedor.Crear("Distribuidora Test", Cuit, recargoFacturaPorcentaje: (decimal)porcentaje);

        act.Should().Throw<DomainException>().WithMessage("*entre 0 y 100*");
    }

    [Fact]
    public void ActualizarDatos_RecargoInvalido_NoModificaNingunDato()
    {
        var proveedor = Proveedor.Crear("Distribuidora Original", Cuit, recargoFacturaPorcentaje: 5m);

        var act = () => proveedor.ActualizarDatos("Distribuidora Nueva", Cuit, recargoFacturaPorcentaje: 150m);

        act.Should().Throw<DomainException>();
        proveedor.RazonSocial.Should().Be("Distribuidora Original");
        proveedor.RecargoFacturaPorcentaje.Should().Be(5m);
    }
}
