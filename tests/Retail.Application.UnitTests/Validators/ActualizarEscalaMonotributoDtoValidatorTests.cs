using FluentAssertions;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Monotributo;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>Validación de frontera de la actualización de una escala del monotributo (MM-02).</summary>
public class ActualizarEscalaMonotributoDtoValidatorTests
{
    private readonly ActualizarEscalaMonotributoDtoValidator _sut = new();

    private static ActualizarEscalaMonotributoDto Crear(
        string fuente = "https://arca.gob.ar/monotributo",
        decimal precioMaximo = 5_000m,
        decimal? porcentaje = 80m,
        IReadOnlyList<CategoriaMonotributoDto>? categorias = null)
    {
        return new ActualizarEscalaMonotributoDto
        {
            Fuente = fuente,
            PrecioUnitarioMaximo = precioMaximo,
            PorcentajeComprasExclusion = porcentaje,
            Categorias = categorias ?? EscalaMonotributoDePrueba.Categorias()
        };
    }

    [Fact]
    public void Validate_DatosCorrectos_EsValido()
    {
        _sut.Validate(Crear()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_SinPorcentajeDeCompras_EsValido()
    {
        _sut.Validate(Crear(porcentaje: null)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_FuenteVacia_EsInvalido(string fuente)
    {
        _sut.Validate(Crear(fuente: fuente)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_FuenteDe500Caracteres_EsValidaYDe501No()
    {
        _sut.Validate(Crear(fuente: new string('f', 500))).IsValid.Should().BeTrue();
        _sut.Validate(Crear(fuente: new string('f', 501))).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_PrecioMaximoNoPositivo_EsInvalido(double precio)
    {
        _sut.Validate(Crear(precioMaximo: (decimal)precio)).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(-5)]
    public void Validate_PorcentajeFueraDeUnoACien_EsInvalido(double porcentaje)
    {
        _sut.Validate(Crear(porcentaje: (decimal)porcentaje)).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void Validate_PorcentajeEnLosExtremos_EsValido(double porcentaje)
    {
        _sut.Validate(Crear(porcentaje: (decimal)porcentaje)).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_ConDiezCategorias_EsInvalido()
    {
        var diez = EscalaMonotributoDePrueba.Categorias().Take(10).ToList();

        _sut.Validate(Crear(categorias: diez)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ConLetraRepetida_EsInvalido()
    {
        var categorias = EscalaMonotributoDePrueba.Categorias().ToList();
        categorias[10] = categorias[10] with { Letra = 'J' };

        _sut.Validate(Crear(categorias: categorias)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ConLetraFueraDeAaK_EsInvalido()
    {
        var categorias = EscalaMonotributoDePrueba.Categorias().ToList();
        categorias[10] = categorias[10] with { Letra = 'L' };

        _sut.Validate(Crear(categorias: categorias)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_CategoriaConUnValorEnCero_EsInvalido()
    {
        var categorias = EscalaMonotributoDePrueba.Categorias().ToList();
        categorias[3] = categorias[3] with { EnergiaKwh = 0m };

        _sut.Validate(Crear(categorias: categorias)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_CategoriasDesordenadasPeroCompletas_EsValido()
    {
        var categorias = EscalaMonotributoDePrueba.Categorias().Reverse().ToList();

        _sut.Validate(Crear(categorias: categorias)).IsValid.Should().BeTrue();
    }
}
