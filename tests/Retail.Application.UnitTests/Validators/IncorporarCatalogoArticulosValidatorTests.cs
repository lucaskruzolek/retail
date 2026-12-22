using FluentAssertions;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Validators.Proveedores;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>
/// Contrato de incorporación con la clasificación por ítem (Track 6.6, R-7, M-34).
/// </summary>
public class IncorporarCatalogoArticulosValidatorTests
{
    private readonly IncorporarCatalogoArticulosValidator _validator = new();

    [Fact]
    public void Validar_ItemConClasificacionCompleta_EsValido()
    {
        var dto = Dto(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 1,
            PorcentajeGanancia = 40m,
            IdCategoria = 3,
            IdCategoriaSugerida = 3,
            SinMarcaConfirmada = true,
            IdMarcaSugerida = 7
        });

        _validator.Validate(dto).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(1003)]
    [InlineData(1003.5)]
    [InlineData(1003.55)]
    public void Validar_PrecioManualConHastaDosDecimales_EsValido(double precio)
    {
        var dto = Dto(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, PrecioVentaManual = (decimal)precio });

        _validator.Validate(dto).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    [InlineData(1003.555)]
    public void Validar_PrecioManualNoPositivoOConTresDecimales_EsInvalido(double precio)
    {
        var dto = Dto(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, PrecioVentaManual = (decimal)precio });

        _validator.Validate(dto).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validar_SinItems_EsInvalido()
    {
        _validator.Validate(new IncorporarCatalogoArticulosDto()).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validar_MarcaYSinMarcaALaVez_EsInvalido()
    {
        var dto = Dto(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, IdMarca = 7, SinMarcaConfirmada = true });

        var resultado = _validator.Validate(dto);

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("Sin marca");
    }

    [Fact]
    public void Validar_ItemRepetido_EsInvalido()
    {
        var item = new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m };

        _validator.Validate(Dto(item, item)).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, null, null, null)]
    [InlineData(null, 0, null, null)]
    [InlineData(null, null, -1, null)]
    [InlineData(null, null, null, 0)]
    public void Validar_IdentificadorDeClasificacionNoPositivo_EsInvalido(int? categoria, int? categoriaSugerida, int? marca, int? marcaSugerida)
    {
        var dto = Dto(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 1,
            PorcentajeGanancia = 40m,
            IdCategoria = categoria,
            IdCategoriaSugerida = categoriaSugerida,
            IdMarca = marca,
            IdMarcaSugerida = marcaSugerida
        });

        _validator.Validate(dto).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData(-1, 5)]
    [InlineData(0, -1)]
    public void Validar_StockNegativo_EsInvalido(int stockInicial, int stockMinimo)
    {
        var dto = Dto(new ItemIncorporacionArticuloDto
        {
            IdCatalogo = 1,
            PorcentajeGanancia = 40m,
            StockInicial = stockInicial,
            StockMinimo = stockMinimo
        });

        var resultado = _validator.Validate(dto);

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("no puede ser negativo");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("7791234567011", true)]
    [InlineData("ABC", false)]
    public void Validar_CodigoBarrasNuevo_EsOpcionalYSoloAdmiteDigitos(string? codigo, bool esValido)
    {
        var dto = Dto(new ItemIncorporacionArticuloDto { IdCatalogo = 1, PorcentajeGanancia = 40m, CodigoBarrasNuevo = codigo });

        _validator.Validate(dto).IsValid.Should().Be(esValido);
    }

    private static IncorporarCatalogoArticulosDto Dto(params ItemIncorporacionArticuloDto[] items)
    {
        return new IncorporarCatalogoArticulosDto { Items = items };
    }
}
