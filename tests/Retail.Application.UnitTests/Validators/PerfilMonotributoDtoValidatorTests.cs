using FluentAssertions;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Validators.Monotributo;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>Validación de frontera del perfil del monotributo (MM-06).</summary>
public class PerfilMonotributoDtoValidatorTests
{
    private readonly PerfilMonotributoDtoValidator _sut = new();

    [Theory]
    [InlineData('A')]
    [InlineData('K')]
    [InlineData('c')]
    public void Validate_CategoriaDeAaK_EsValido(char categoria)
    {
        _sut.Validate(new PerfilMonotributoDto(categoria, 40m, 3_000m, 0m)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData('L')]
    [InlineData('Z')]
    [InlineData('1')]
    [InlineData(' ')]
    public void Validate_CategoriaFueraDeRango_EsInvalido(char categoria)
    {
        _sut.Validate(new PerfilMonotributoDto(categoria, 40m, 3_000m, 0m)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ValoresEnCero_EsValido()
    {
        _sut.Validate(new PerfilMonotributoDto('A', 0m, 0m, 0m)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    public void Validate_ValorNegativo_EsInvalido(double superficie, double energia, double alquileres)
    {
        var dto = new PerfilMonotributoDto('A', (decimal)superficie, (decimal)energia, (decimal)alquileres);

        _sut.Validate(dto).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ValoresQueNoEntranEnLaColumna_EsInvalido()
    {
        _sut.Validate(new PerfilMonotributoDto('A', 100_000_000m, 0m, 0m)).IsValid.Should().BeFalse();
        _sut.Validate(new PerfilMonotributoDto('A', 0m, 100_000_000m, 0m)).IsValid.Should().BeFalse();
        _sut.Validate(new PerfilMonotributoDto('A', 0m, 0m, 1_000_000_000_000_000m)).IsValid.Should().BeFalse();
    }
}
