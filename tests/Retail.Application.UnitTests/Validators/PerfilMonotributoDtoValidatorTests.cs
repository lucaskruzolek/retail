using FluentAssertions;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Validators.Monotributo;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>Validación de frontera del perfil del monotributo (MM-06): solo la categoría declarada (MM-26).</summary>
public class PerfilMonotributoDtoValidatorTests
{
    private readonly PerfilMonotributoDtoValidator _sut = new();

    [Theory]
    [InlineData('A')]
    [InlineData('K')]
    [InlineData('c')]
    public void Validate_CategoriaDeAaK_EsValido(char categoria)
    {
        _sut.Validate(new PerfilMonotributoDto(categoria)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData('L')]
    [InlineData('Z')]
    [InlineData('1')]
    [InlineData(' ')]
    public void Validate_CategoriaFueraDeRango_EsInvalido(char categoria)
    {
        _sut.Validate(new PerfilMonotributoDto(categoria)).IsValid.Should().BeFalse();
    }
}
