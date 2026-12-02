using FluentAssertions;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.ValueObjects;

public class FormatoPlanillaTests
{
    [Fact]
    public void Crear_DatosValidos_RecortaEspaciosYConservaLosValores()
    {
        var formato = FormatoPlanilla.Crear(" COD ", " DESC ", " COSTO ", " EAN ", " RUB ", " CAT ", " MAR ", 3);

        formato.ColumnaCodigo.Should().Be("COD");
        formato.ColumnaDescripcion.Should().Be("DESC");
        formato.ColumnaPrecioCosto.Should().Be("COSTO");
        formato.ColumnaCodigoBarras.Should().Be("EAN");
        formato.ColumnaRubro.Should().Be("RUB");
        formato.ColumnaCategoria.Should().Be("CAT");
        formato.ColumnaMarca.Should().Be("MAR");
        formato.FilaEncabezado.Should().Be(3);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_ColumnasOpcionalesVacias_QuedanNulas(string? vacio)
    {
        var formato = FormatoPlanilla.Crear("COD", "DESC", "COSTO", vacio, vacio, vacio, vacio, 1);

        formato.ColumnaCodigoBarras.Should().BeNull();
        formato.ColumnaRubro.Should().BeNull();
        formato.ColumnaCategoria.Should().BeNull();
        formato.ColumnaMarca.Should().BeNull();
    }

    [Theory]
    [InlineData("", "DESC", "COSTO")]
    [InlineData("COD", "  ", "COSTO")]
    [InlineData("COD", "DESC", "")]
    public void Crear_ColumnaObligatoriaVacia_LanzaDomainException(string codigo, string descripcion, string precio)
    {
        var act = () => FormatoPlanilla.Crear(codigo, descripcion, precio, null, null, null, null, 1);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Crear_NombreDeColumnaDemasiadoLargo_LanzaDomainException()
    {
        var act = () => FormatoPlanilla.Crear("COD", "DESC", "COSTO", null, new string('R', 101), null, null, 1);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Crear_NombreDeColumnaConElLargoMaximo_Acepta()
    {
        var act = () => FormatoPlanilla.Crear(new string('C', 100), "DESC", "COSTO", null, null, null, null, 1);

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Crear_FilaEncabezadoMenorQueUno_LanzaDomainException(int fila)
    {
        var act = () => FormatoPlanilla.Crear("COD", "DESC", "COSTO", null, null, null, null, fila);

        act.Should().Throw<DomainException>();
    }
}
