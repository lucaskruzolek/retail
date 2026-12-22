using FluentAssertions;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.ValueObjects;

public class DescuentoComercialTests
{
    [Theory]
    [InlineData(TipoDescuentoEnum.Porcentaje, 0)]
    [InlineData(TipoDescuentoEnum.Porcentaje, -1)]
    [InlineData(TipoDescuentoEnum.Porcentaje, 100.01)]
    [InlineData(TipoDescuentoEnum.Porcentaje, 1.005)]
    [InlineData(TipoDescuentoEnum.Monto, 0)]
    [InlineData(TipoDescuentoEnum.Monto, 0.001)]
    [InlineData((TipoDescuentoEnum)9, 10)]
    public void Crear_ValorOTipoInvalido_LanzaDomainException(TipoDescuentoEnum tipo, decimal valor)
    {
        var act = () => DescuentoComercial.Crear(tipo, valor);

        act.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData(10, 1235, 124)]
    [InlineData(10, 1245, 125)]
    [InlineData(10, 1234, 123)]
    [InlineData(100, 1234.56, 1234.56)]
    public void CalcularSobre_Porcentaje_RedondeaAPesosAlejandoseDelCero(decimal porcentaje, decimal importe, decimal esperado)
    {
        var sut = DescuentoComercial.Crear(TipoDescuentoEnum.Porcentaje, porcentaje);

        sut.CalcularSobre(importe).Should().Be(esperado);
    }

    [Theory]
    [InlineData(200, 1000, 200)]
    [InlineData(200, 150, 150)]
    [InlineData(200, 0, 0)]
    public void CalcularSobre_Monto_NuncaSuperaElImporte(decimal monto, decimal importe, decimal esperado)
    {
        var sut = DescuentoComercial.Crear(TipoDescuentoEnum.Monto, monto);

        sut.CalcularSobre(importe).Should().Be(esperado);
    }

    [Fact]
    public void Desde_SinTipoOSinValor_DevuelveNull()
    {
        DescuentoComercial.Desde(null, 10m).Should().BeNull();
        DescuentoComercial.Desde(TipoDescuentoEnum.Monto, null).Should().BeNull();
    }
}
