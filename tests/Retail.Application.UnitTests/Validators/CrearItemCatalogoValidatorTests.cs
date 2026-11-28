using FluentAssertions;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Validators.Proveedores;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Xunit;

namespace Retail.Application.UnitTests.Validators;

public class CrearItemCatalogoValidatorTests
{
    private readonly CrearItemCatalogoValidator _validator = new();

    private static readonly CrearItemCatalogoDto AltaValida = new()
    {
        IdProveedor = 1,
        CodigoProveedor = "COD-001",
        Descripcion = "Cuaderno Rivadavia",
        CostoReposicion = 2500m,
        CodigoBarras = "7791234567890",
        RubroProveedor = "Papelería",
        CategoriaProveedor = "Cuadernos",
        MarcaProveedor = "Rivadavia"
    };

    [Fact]
    public void Validate_ConDatosValidos_Pasa()
    {
        _validator.Validate(AltaValida).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_SoloConLosDatosObligatorios_Pasa()
    {
        var dto = new CrearItemCatalogoDto { IdProveedor = 1, CodigoProveedor = "A", Descripcion = "B", CostoReposicion = 1m };

        _validator.Validate(dto).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_SinProveedor_Falla()
    {
        var result = _validator.Validate(AltaValida with { IdProveedor = 0 });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.IdProveedor));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ConCodigoVacio_Falla(string codigo)
    {
        var result = _validator.Validate(AltaValida with { CodigoProveedor = codigo });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.CodigoProveedor));
    }

    [Fact]
    public void Validate_ConCodigoMasLargoQueElMaximo_Falla()
    {
        var result = _validator.Validate(AltaValida with { CodigoProveedor = new string('A', CatalogoProveedor.LongitudMaximaCodigo + 1) });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.CodigoProveedor));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_ConDescripcionVacia_Falla(string descripcion)
    {
        var result = _validator.Validate(AltaValida with { Descripcion = descripcion });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.Descripcion));
    }

    [Fact]
    public void Validate_ConDescripcionMasLargaQueElMaximo_Falla()
    {
        var result = _validator.Validate(AltaValida with { Descripcion = new string('D', CatalogoProveedor.LongitudMaximaDescripcion + 1) });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.Descripcion));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_ConCostoNoPositivo_Falla(decimal costo)
    {
        var result = _validator.Validate(AltaValida with { CostoReposicion = costo });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.CostoReposicion));
    }

    [Fact]
    public void Validate_ConCodigoDeBarrasMasLargoQueElMaximo_Falla()
    {
        var result = _validator.Validate(AltaValida with { CodigoBarras = new string('9', CatalogoProveedor.LongitudMaximaCodigoBarras + 1) });

        result.Errors.Should().ContainSingle(e => e.PropertyName == nameof(CrearItemCatalogoDto.CodigoBarras));
    }

    [Fact]
    public void Validate_ConTextosDelProveedorMasLargosQueElMaximo_FallaEnCadaUno()
    {
        var largo = new string('X', ReglasClasificacion.LongitudMaximaTextoDeProveedor + 1);

        var result = _validator.Validate(AltaValida with { RubroProveedor = largo, CategoriaProveedor = largo, MarcaProveedor = largo });

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(
            nameof(CrearItemCatalogoDto.RubroProveedor),
            nameof(CrearItemCatalogoDto.CategoriaProveedor),
            nameof(CrearItemCatalogoDto.MarcaProveedor));
    }
}
