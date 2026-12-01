using FluentAssertions;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.ValueObjects;

public class DesgloseIvaTests
{
    private static RenglonGravable Gravado21(decimal subtotal) => new(TratamientoIvaEnum.Gravado21, subtotal);

    private static RenglonGravable Gravado105(decimal subtotal) => new(TratamientoIvaEnum.Gravado10_5, subtotal);

    private static RenglonGravable Exento(decimal subtotal) => new(TratamientoIvaEnum.Exento, subtotal);

    [Fact]
    public void Calcular_EjemploDelPlan_DesglosaNetoIvaYExento()
    {
        var desglose = DesgloseIva.Calcular(
            [Gravado21(2420m), Exento(10000m)], 1242m, TipoComprobanteFiscalEnum.FacturaB);

        desglose.ImporteNetoGravado.Should().Be(1800m);
        desglose.ImporteIva.Should().Be(378m);
        desglose.ImporteExento.Should().Be(9000m);
        desglose.ImporteTotal.Should().Be(11178m);
        desglose.Alicuotas.Should().ContainSingle()
            .Which.Should().Be(new AlicuotaDesglosada(TratamientoIvaEnum.Gravado21, 1800m, 378m));
    }

    [Fact]
    public void Calcular_FacturaC_NoDiscriminaIva()
    {
        var desglose = DesgloseIva.Calcular(
            [Gravado21(2420m), Exento(10000m)], 1242m, TipoComprobanteFiscalEnum.FacturaC);

        desglose.ImporteNetoGravado.Should().Be(11178m);
        desglose.ImporteIva.Should().Be(0m);
        desglose.ImporteExento.Should().Be(0m);
        desglose.ImporteTotal.Should().Be(11178m);
        desglose.Alicuotas.Should().BeEmpty();
    }

    [Fact]
    public void Calcular_DescuentoQueNoDivideExacto_LaSumaCierraAlCentavo()
    {
        var desglose = DesgloseIva.Calcular(
            [Gravado21(100m), Gravado105(100m), Exento(100m)], 10m, TipoComprobanteFiscalEnum.FacturaA);

        desglose.ImporteTotal.Should().Be(290m);
        (desglose.ImporteNetoGravado + desglose.ImporteIva + desglose.ImporteExento)
            .Should().Be(desglose.ImporteTotal);
        desglose.Alicuotas.Sum(a => a.BaseImponible + a.Importe)
            .Should().Be(desglose.ImporteTotal - desglose.ImporteExento);
    }

    [Fact]
    public void Calcular_ResiduoDeCentavos_SeAsignaAlGrupoDeMenorEnumEnCasoDeEmpate()
    {
        // 0,01 prorrateado entre tres grupos iguales da 0,00 a cada uno: el residuo va al de menor valor de enum.
        var desglose = DesgloseIva.Calcular(
            [Gravado21(100m), Gravado105(100m), Exento(100m)], 0.01m, TipoComprobanteFiscalEnum.FacturaB);

        desglose.ImporteTotal.Should().Be(299.99m);
        var alicuota21 = desglose.Alicuotas.Single(a => a.Tratamiento == TratamientoIvaEnum.Gravado21);
        (alicuota21.BaseImponible + alicuota21.Importe).Should().Be(99.99m);
        (desglose.ImporteNetoGravado + desglose.ImporteIva + desglose.ImporteExento).Should().Be(299.99m);
    }

    [Fact]
    public void Calcular_SoloExentos_NoTieneNetoNiIvaNiAlicuotas()
    {
        var desglose = DesgloseIva.Calcular([Exento(500m), Exento(250m)], 0m, TipoComprobanteFiscalEnum.FacturaB);

        desglose.ImporteExento.Should().Be(750m);
        desglose.ImporteNetoGravado.Should().Be(0m);
        desglose.ImporteIva.Should().Be(0m);
        desglose.Alicuotas.Should().BeEmpty();
    }

    [Fact]
    public void Calcular_AlicuotaDiezConCinco_DesglosaCorrectamente()
    {
        var desglose = DesgloseIva.Calcular([Gravado105(1105m)], 0m, TipoComprobanteFiscalEnum.FacturaB);

        desglose.ImporteNetoGravado.Should().Be(1000m);
        desglose.ImporteIva.Should().Be(105m);
    }

    [Fact]
    public void Calcular_VariasAlicuotasYRenglonesDelMismoTratamiento_AgrupaPorTratamientoOrdenado()
    {
        var desglose = DesgloseIva.Calcular(
            [Gravado105(1105m), Gravado21(121m), Gravado21(242m)], 0m, TipoComprobanteFiscalEnum.FacturaA);

        desglose.Alicuotas.Should().Equal(
            new AlicuotaDesglosada(TratamientoIvaEnum.Gravado21, 300m, 63m),
            new AlicuotaDesglosada(TratamientoIvaEnum.Gravado10_5, 1000m, 105m));
        desglose.ImporteNetoGravado.Should().Be(1300m);
        desglose.ImporteIva.Should().Be(168m);
    }

    [Fact]
    public void Calcular_SinRenglones_LanzaDomainException()
    {
        var act = () => DesgloseIva.Calcular([], 0m, TipoComprobanteFiscalEnum.FacturaB);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Calcular_SubtotalNegativo_LanzaDomainException()
    {
        var act = () => DesgloseIva.Calcular([Gravado21(-1m), Gravado21(100m)], 0m, TipoComprobanteFiscalEnum.FacturaB);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Calcular_TipoNoDefinido_LanzaDomainException()
    {
        var act = () => DesgloseIva.Calcular([Gravado21(100m)], 0m, (TipoComprobanteFiscalEnum)99);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Calcular_TratamientoNoDefinido_LanzaDomainException()
    {
        var act = () => DesgloseIva.Calcular(
            [new RenglonGravable((TratamientoIvaEnum)99, 100m)], 0m, TipoComprobanteFiscalEnum.FacturaB);

        act.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Calcular_DescuentoFueraDeRango_LanzaDomainException(int descuento)
    {
        var act = () => DesgloseIva.Calcular([Gravado21(100m)], descuento, TipoComprobanteFiscalEnum.FacturaB);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Calcular_DescuentoIgualAlSubtotal_LanzaPorTotalCero()
    {
        var act = () => DesgloseIva.Calcular([Gravado21(100m)], 100m, TipoComprobanteFiscalEnum.FacturaB);

        act.Should().Throw<DomainException>();
    }
}
