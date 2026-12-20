using FluentAssertions;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Validators.Gastos;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

public class DatosGastoValidatorTests
{
    private readonly DatosGastoValidator _sut = new();

    private static DatosGastoDto Datos(
        decimal monto = 1000m,
        string descripcion = "Luz",
        string tipo = "FACTURA",
        string? numero = "0001-1",
        int? idProveedor = null,
        DateTime? fecha = null,
        CategoriaGastoEnum categoria = CategoriaGastoEnum.ServiciosPublicos)
    {
        return new DatosGastoDto
        {
            FechaEmision = fecha ?? DateTime.UtcNow,
            Monto = monto,
            Categoria = categoria,
            Descripcion = descripcion,
            TipoComprobante = tipo,
            NumeroComprobante = numero,
            IdProveedor = idProveedor
        };
    }

    [Fact]
    public void Validate_DatosCompletos_EsValido()
    {
        _sut.Validate(Datos()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_RemitoSinNumeroNiProveedor_EsValido()
    {
        _sut.Validate(Datos(tipo: "REMITO", numero: null)).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_MontoNoPositivo_NoEsValido(double monto)
    {
        _sut.Validate(Datos(monto: (decimal)monto)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_DescripcionVacia_NoEsValido()
    {
        _sut.Validate(Datos(descripcion: " ")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_DescripcionDemasiadoLarga_NoEsValido()
    {
        _sut.Validate(Datos(descripcion: new string('a', 201))).IsValid.Should().BeFalse();
    }

    [Theory]
    [InlineData("TICKET")]
    [InlineData("")]
    public void Validate_TipoNoAdmitido_NoEsValido(string tipo)
    {
        _sut.Validate(Datos(tipo: tipo)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_FacturaSinNumero_NoEsValido()
    {
        _sut.Validate(Datos(numero: "")).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_NumeroDemasiadoLargo_NoEsValido()
    {
        _sut.Validate(Datos(numero: new string('1', 51))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_FechaFutura_NoEsValido()
    {
        _sut.Validate(Datos(fecha: DateTime.UtcNow.AddDays(10))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_ProveedorCero_NoEsValido()
    {
        _sut.Validate(Datos(idProveedor: 0)).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Validate_CategoriaFueraDelEnum_NoEsValido()
    {
        _sut.Validate(Datos(categoria: (CategoriaGastoEnum)99)).IsValid.Should().BeFalse();
    }
}
