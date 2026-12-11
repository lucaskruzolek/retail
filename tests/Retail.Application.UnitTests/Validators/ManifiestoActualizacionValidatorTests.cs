using FluentAssertions;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Validators;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

public class ManifiestoActualizacionValidatorTests
{
    private readonly ManifiestoActualizacionValidator _sut = new();

    private static ManifiestoActualizacionDto Valido() => new()
    {
        Version = "1.3.0",
        Publicado = DateTimeOffset.UtcNow,
        Paquete = "paquetes/1.3.0/Retail-POS-win-x64.zip",
        Sha256 = new string('a', 64),
        TamanoBytes = 187654321,
        UltimaMigracion = "20261128153000_AgregarCondicionIva"
    };

    [Fact]
    public void Validate_ManifiestoCompleto_EsValido()
    {
        _sut.Validate(Valido()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_SinUltimaMigracion_EsValido()
    {
        _sut.Validate(Valido() with { UltimaMigracion = null }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("uno.dos")]
    [InlineData("1.3")]
    public void Validate_VersionInvalida_Falla(string version)
    {
        _sut.Validate(Valido() with { Version = version }).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("/paquetes/1.3.0/a.zip")]
    [InlineData(@"\paquetes\a.zip")]
    [InlineData("paquetes/../secreto.zip")]
    [InlineData("paquetes/1.3.0/a.exe")]
    public void Validate_PaqueteNoRelativoONoZip_Falla(string paquete)
    {
        _sut.Validate(Valido() with { Paquete = paquete }).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("gggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggggg")]
    public void Validate_Sha256NoHexadecimalMinusculaDe64_Falla(string sha256)
    {
        _sut.Validate(Valido() with { Sha256 = sha256 }).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1024L * 1024 * 1024 + 1)]
    public void Validate_TamanoFueraDeRango_Falla(long tamano)
    {
        _sut.Validate(Valido() with { TamanoBytes = tamano }).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1024L * 1024 * 1024)]
    public void Validate_TamanoEnLosLimites_EsValido(long tamano)
    {
        _sut.Validate(Valido() with { TamanoBytes = tamano }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_UltimaMigracionMuyLarga_Falla()
    {
        _sut.Validate(Valido() with { UltimaMigracion = new string('m', 151) }).IsValid.Should().BeFalse();
    }
}
