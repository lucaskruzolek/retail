using FluentAssertions;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Validators.Fiscal;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>Validación de frontera de los datos fiscales del comercio (FE-02, FE-03, FE-20).</summary>
public class CambiarDatosFiscalesValidatorTests
{
    private const string CuitValido = "20123456786";

    private readonly CambiarDatosFiscalesValidator _sut = new();

    private static CambiarDatosFiscalesDto Crear(
        CondicionFiscalEmisorEnum condicion = CondicionFiscalEmisorEnum.ResponsableInscripto,
        string cuit = CuitValido,
        decimal tope = 10_000_000m)
    {
        return new CambiarDatosFiscalesDto
        {
            CondicionFiscalEmisor = condicion,
            CuitEmisor = cuit,
            TopeConsumidorFinalAnonimo = tope
        };
    }

    [Fact]
    public void Validate_DatosCorrectos_EsValido()
    {
        _sut.Validate(Crear()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_CuitConGuiones_EsValido()
    {
        _sut.Validate(Crear(cuit: "20-12345678-6")).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_CuitVacio_PideCompletarElCuit(string cuit)
    {
        var resultado = _sut.Validate(Crear(cuit: cuit));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Complete el CUIT.");
    }

    [Fact]
    public void Validate_CuitConDigitoVerificadorIncorrecto_EsInvalido()
    {
        var resultado = _sut.Validate(Crear(cuit: "20123456780"));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(CambiarDatosFiscalesDto.CuitEmisor));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_TopeNoPositivo_EsInvalido(int tope)
    {
        var resultado = _sut.Validate(Crear(tope: tope));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(CambiarDatosFiscalesDto.TopeConsumidorFinalAnonimo));
    }

    [Fact]
    public void Validate_CondicionNoDefinida_EsInvalida()
    {
        var resultado = _sut.Validate(Crear(condicion: (CondicionFiscalEmisorEnum)99));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(CambiarDatosFiscalesDto.CondicionFiscalEmisor));
    }
}
