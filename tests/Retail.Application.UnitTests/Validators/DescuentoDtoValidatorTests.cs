using FluentAssertions;
using Retail.Application.DTOs.Common;
using Retail.Application.Validators.Common;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

public class DescuentoDtoValidatorTests
{
    private readonly DescuentoDtoValidator _validator = new();

    [Theory]
    [InlineData(TipoDescuentoEnum.Porcentaje, 0.01)]
    [InlineData(TipoDescuentoEnum.Porcentaje, 100)]
    [InlineData(TipoDescuentoEnum.Monto, 999999.99)]
    public void Validate_ValorEnRango_EsValido(TipoDescuentoEnum tipo, decimal valor)
    {
        _validator.Validate(new DescuentoDto(tipo, valor)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(TipoDescuentoEnum.Porcentaje, 0)]
    [InlineData(TipoDescuentoEnum.Porcentaje, 100.01)]
    [InlineData(TipoDescuentoEnum.Monto, -5)]
    [InlineData(TipoDescuentoEnum.Monto, 1.005)]
    [InlineData((TipoDescuentoEnum)7, 5)]
    public void Validate_ValorOTipoFueraDeRango_Falla(TipoDescuentoEnum tipo, decimal valor)
    {
        _validator.Validate(new DescuentoDto(tipo, valor)).IsValid.Should().BeFalse();
    }
}
