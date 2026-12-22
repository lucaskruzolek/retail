using FluentAssertions;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Fiscal;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

/// <summary>Validación de frontera de los datos fiscales del comercio (FE-02, FE-03, FE-20).</summary>
public class CambiarDatosFiscalesValidatorTests
{
    private const string CuitValido = "20123456786";

    private readonly CambiarDatosFiscalesValidator _sut = new(TimeProvider.System);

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

    // ---------- Política de facturación y datos del emisor (Módulo 5.5, VF-02, VF-14) ----------

    private static CambiarDatosFiscalesDto ConEmisor(
        string? razonSocial = "Librería Central S.R.L.",
        string? domicilio = "Av. Corrientes 1234, CABA",
        string? ingresosBrutos = "901-123456-7",
        DateOnly? inicio = null)
    {
        return Crear() with
        {
            RazonSocialEmisor = razonSocial,
            DomicilioComercialEmisor = domicilio,
            IngresosBrutosEmisor = ingresosBrutos,
            InicioActividadesEmisor = inicio ?? new DateOnly(2018, 3, 1)
        };
    }

    [Fact]
    public void Validate_SinPoliticaNiDatosDelEmisor_EsValido()
    {
        _sut.Validate(Crear()).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(PoliticaFacturacionEnum.SiempreFacturar)]
    [InlineData(PoliticaFacturacionEnum.SegunMedioDePago)]
    [InlineData(PoliticaFacturacionEnum.Manual)]
    public void Validate_PoliticaDefinida_EsValido(PoliticaFacturacionEnum politica)
    {
        _sut.Validate(Crear() with { PoliticaFacturacion = politica }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_PoliticaNoDefinida_EsInvalida()
    {
        var resultado = _sut.Validate(Crear() with { PoliticaFacturacion = (PoliticaFacturacionEnum)99 });

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Elija la política de facturación.");
    }

    [Fact]
    public void Validate_DatosDelEmisorCompletos_EsValido()
    {
        _sut.Validate(ConEmisor()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_DatosDelEmisorEnLosLargosMaximos_EsValido()
    {
        var dto = ConEmisor(new string('a', 150), new string('b', 200), new string('1', 20));

        _sut.Validate(dto).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(null, "Domicilio", "123", "razón social")]
    [InlineData("  ", "Domicilio", "123", "razón social")]
    [InlineData("Razón", null, "123", "domicilio")]
    [InlineData("Razón", "Domicilio", null, "Ingresos Brutos")]
    [InlineData("Razón", "Domicilio", "   ", "Ingresos Brutos")]
    public void Validate_EmisorConUnDatoFaltante_ExigeLosCuatro(string? razonSocial, string? domicilio, string? ingresosBrutos, string campo)
    {
        var resultado = _sut.Validate(ConEmisor(razonSocial, domicilio, ingresosBrutos));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain(campo).And.Contain("obligatori");
    }

    [Fact]
    public void Validate_EmisorSinFechaDeInicio_ExigeLosCuatro()
    {
        var dto = ConEmisor() with { InicioActividadesEmisor = null };

        var resultado = _sut.Validate(dto);

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("inicio de actividades");
    }

    [Fact]
    public void Validate_RazonSocialDe151Caracteres_EsInvalida()
    {
        var resultado = _sut.Validate(ConEmisor(razonSocial: new string('a', 151)));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("150");
    }

    [Fact]
    public void Validate_DomicilioDe201Caracteres_EsInvalido()
    {
        var resultado = _sut.Validate(ConEmisor(domicilio: new string('a', 201)));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("200");
    }

    [Fact]
    public void Validate_IngresosBrutosDe21Caracteres_EsInvalido()
    {
        var resultado = _sut.Validate(ConEmisor(ingresosBrutos: new string('1', 21)));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("20");
    }

    [Fact]
    public void Validate_InicioDeActividadesFuturo_EsInvalido()
    {
        var reloj = new RelojDePrueba(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
        var validador = new CambiarDatosFiscalesValidator(reloj);

        var resultado = validador.Validate(ConEmisor(inicio: new DateOnly(2026, 12, 2)));

        resultado.IsValid.Should().BeFalse();
        resultado.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("futura");
    }

    [Fact]
    public void Validate_InicioDeActividadesDeHoy_EsValido()
    {
        var reloj = new RelojDePrueba(new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero));
        var validador = new CambiarDatosFiscalesValidator(reloj);

        validador.Validate(ConEmisor(inicio: new DateOnly(2026, 12, 1))).IsValid.Should().BeTrue();
    }
}
