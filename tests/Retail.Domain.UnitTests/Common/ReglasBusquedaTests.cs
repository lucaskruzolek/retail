using FluentAssertions;
using Retail.Domain.Common;
using Xunit;

namespace Retail.Domain.UnitTests.Common;

public class ReglasBusquedaTests
{
    [Theory]
    [InlineData("carpeta gris laprida")]
    [InlineData("laprida   carpeta GRIS")]
    [InlineData("carp lapri")]
    [InlineData("")]
    public void Coincide_ConTodasLasPalabrasEnCualquierOrden_DevuelveTrue(string termino)
    {
        ReglasBusqueda.Coincide(termino, "Carpeta gris c/c Laprida").Should().BeTrue();
    }

    [Fact]
    public void Coincide_ConUnaPalabraQueNoEsta_DevuelveFalse()
    {
        ReglasBusqueda.Coincide("carpeta azul", "Carpeta gris c/c Laprida").Should().BeFalse();
    }

    [Fact]
    public void Coincide_ConPalabrasRepartidasEntreCampos_DevuelveTrue()
    {
        ReglasBusqueda.Coincide("carpeta laprida", "Carpeta gris", "Laprida").Should().BeTrue();
    }

    [Fact]
    public void Coincide_IgnoraTildesPeroDistingueLaEnie()
    {
        ReglasBusqueda.Coincide("lapiz", "Lápiz negro").Should().BeTrue();
        ReglasBusqueda.Coincide("ano", "Año nuevo").Should().BeFalse();
    }

    [Theory]
    [InlineData("Carpeta gris oficio", 0)]
    [InlineData("Set carpeta gris", 1)]
    [InlineData("Carpeta escolar gris", 2)]
    [InlineData("Separador para carpeta, gris", 3)]
    public void Relevancia_SegunCercaniaALoEscrito_DevuelveElNivel(string texto, int esperado)
    {
        ReglasBusqueda.Relevancia(texto, "carpeta gris").Should().Be(esperado);
    }
}
