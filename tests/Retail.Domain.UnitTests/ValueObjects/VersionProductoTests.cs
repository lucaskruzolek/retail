using FluentAssertions;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.ValueObjects;

public class VersionProductoTests
{
    private static readonly string[] TextosEnOrden = ["1.3.0-alpha", "1.3.0-alpha.1", "1.3.0-beta", "1.3.0-rc.2", "1.3.0-rc.10", "1.3.0"];

    [Theory]
    [InlineData("1.3.0", 1, 3, 0, null)]
    [InlineData("v1.3.0", 1, 3, 0, null)]
    [InlineData("V2.0.15", 2, 0, 15, null)]
    [InlineData("1.3.0+abc123", 1, 3, 0, null)]
    [InlineData("v1.3.0-rc.1+build.7", 1, 3, 0, "rc.1")]
    [InlineData("  1.3.0-beta  ", 1, 3, 0, "beta")]
    public void Parse_TextoValido_DescomponeLaVersion(string texto, int mayor, int menor, int parche, string? preliminar)
    {
        var version = VersionProducto.Parse(texto);

        version.Mayor.Should().Be(mayor);
        version.Menor.Should().Be(menor);
        version.Parche.Should().Be(parche);
        version.Preliminar.Should().Be(preliminar);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1.3")]
    [InlineData("1.3.0.1")]
    [InlineData("a.b.c")]
    [InlineData("1.3.0-")]
    [InlineData("1.3.0-rc..1")]
    [InlineData("1.3.0-rc.01")]
    [InlineData("-1.3.0")]
    [InlineData("99999999999.0.0")]
    public void Parse_TextoInvalido_LanzaDomainException(string texto)
    {
        var accion = () => VersionProducto.Parse(texto);

        accion.Should().Throw<DomainException>();
    }

    [Fact]
    public void TryParse_Nulo_DevuelveFalso()
    {
        VersionProducto.TryParse(null, out var version).Should().BeFalse();
        version.Should().BeNull();
    }

    [Fact]
    public void TryParse_TextoValido_DevuelveVerdadero()
    {
        VersionProducto.TryParse("1.0.0", out var version).Should().BeTrue();
        version.Should().NotBeNull();
    }

    [Theory]
    [InlineData("1.10.0", "1.9.0")]
    [InlineData("2.0.0", "1.99.99")]
    [InlineData("1.3.1", "1.3.0")]
    [InlineData("1.3.0", "1.3.0-rc.1")]
    [InlineData("1.3.0-alpha.1", "1.3.0-alpha")]
    [InlineData("1.3.0-beta", "1.3.0-alpha.1")]
    [InlineData("1.3.0-rc.10", "1.3.0-rc.2")]
    [InlineData("1.3.0-rc.1", "1.3.0-1")]
    public void Comparacion_PrimeroEsMayorQueSegundo_RespetaSemVer(string mayor, string menor)
    {
        var a = VersionProducto.Parse(mayor);
        var b = VersionProducto.Parse(menor);

        (a > b).Should().BeTrue();
        (b < a).Should().BeTrue();
        (a >= b).Should().BeTrue();
        (b <= a).Should().BeTrue();
        (a == b).Should().BeFalse();
        (a != b).Should().BeTrue();
        a.CompareTo(b).Should().BePositive();
        b.CompareTo(a).Should().BeNegative();
    }

    [Fact]
    public void Comparacion_OrdenCompletoDeLosPreliminares_EsElDeSemVer()
    {
        var ordenadas = TextosEnOrden
            .Select(VersionProducto.Parse)
            .ToList();

        var mezcladas = ordenadas.AsEnumerable().Reverse().OrderBy(v => v).ToList();

        mezcladas.Should().Equal(ordenadas);
    }

    [Fact]
    public void Igualdad_MismaVersionConOSinPrefijoYCompilacion_SonIguales()
    {
        var a = VersionProducto.Parse("v1.3.0+abc");
        var b = VersionProducto.Parse("1.3.0");

        a.Equals(b).Should().BeTrue();
        (a == b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Fact]
    public void Igualdad_ConNulo_EsFalsaYNoLanza()
    {
        var a = VersionProducto.Parse("1.0.0");
        VersionProducto? nulo = null;

        a.Equals(nulo).Should().BeFalse();
        a.CompareTo(nulo).Should().BePositive();
        (a == nulo).Should().BeFalse();
    }

    [Theory]
    [InlineData("v1.3.0+build", "1.3.0")]
    [InlineData("1.3.0-rc.1", "1.3.0-rc.1")]
    [InlineData("V2.0.15-beta+x", "2.0.15-beta")]
    public void ToString_DevuelveLaFormaCanonica(string texto, string esperado)
    {
        VersionProducto.Parse(texto).ToString().Should().Be(esperado);
    }
}
