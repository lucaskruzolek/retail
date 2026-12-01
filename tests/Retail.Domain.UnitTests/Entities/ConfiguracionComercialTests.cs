using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class ConfiguracionComercialTests
{
    [Fact]
    public void Constructor_SinCambios_RedondeaAlEnteroMasCercano()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.RedondeoPrecio.Should().Be(RedondeoPrecioEnum.EnteroMasCercano);
    }

    [Fact]
    public void CambiarRedondeoPrecio_PoliticaValida_LaAsigna()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarRedondeoPrecio(RedondeoPrecioEnum.MultiploDe10Superior);

        configuracion.RedondeoPrecio.Should().Be(RedondeoPrecioEnum.MultiploDe10Superior);
    }

    [Fact]
    public void CambiarRedondeoPrecio_PoliticaInexistente_LanzaDomainExceptionSinCambiar()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarRedondeoPrecio((RedondeoPrecioEnum)99);

        accion.Should().Throw<DomainException>();
        configuracion.RedondeoPrecio.Should().Be(RedondeoPrecioEnum.EnteroMasCercano);
    }

    [Fact]
    public void Constructor_SinCambios_UsaValoresFiscalesPorDefecto()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.ResponsableInscripto);
        configuracion.CuitEmisor.Should().BeNull();
        configuracion.TieneDatosFiscales.Should().BeFalse();
        configuracion.TopeConsumidorFinalAnonimo.Should().Be(ConfiguracionComercial.TopeConsumidorFinalAnonimoPorDefecto);
        ConfiguracionComercial.TopeConsumidorFinalAnonimoPorDefecto.Should().Be(10_000_000m);
    }

    [Fact]
    public void CambiarDatosFiscales_CuitConSeparadores_GuardaLaFormaCanonica()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.Monotributo, "30-71234567-1");

        configuracion.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.Monotributo);
        configuracion.CuitEmisor.Should().Be("30712345671");
        configuracion.TieneDatosFiscales.Should().BeTrue();
    }

    [Theory]
    [InlineData("30712345672")]
    [InlineData("123")]
    [InlineData("")]
    public void CambiarDatosFiscales_CuitInvalido_LanzaDomainExceptionSinCambiar(string cuit)
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.Monotributo, cuit);

        accion.Should().Throw<DomainException>();
        configuracion.CuitEmisor.Should().BeNull();
        configuracion.CondicionFiscalEmisor.Should().Be(CondicionFiscalEmisorEnum.ResponsableInscripto);
    }

    [Fact]
    public void CambiarDatosFiscales_CondicionInexistente_LanzaDomainExceptionSinCambiar()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosFiscales((CondicionFiscalEmisorEnum)99, "30712345671");

        accion.Should().Throw<DomainException>();
        configuracion.TieneDatosFiscales.Should().BeFalse();
    }

    [Fact]
    public void CambiarTopeConsumidorFinalAnonimo_ValorPositivo_LoAsigna()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarTopeConsumidorFinalAnonimo(12_500_000m);

        configuracion.TopeConsumidorFinalAnonimo.Should().Be(12_500_000m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CambiarTopeConsumidorFinalAnonimo_NoPositivo_LanzaDomainExceptionSinCambiar(int tope)
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarTopeConsumidorFinalAnonimo(tope);

        accion.Should().Throw<DomainException>();
        configuracion.TopeConsumidorFinalAnonimo.Should().Be(ConfiguracionComercial.TopeConsumidorFinalAnonimoPorDefecto);
    }
}
