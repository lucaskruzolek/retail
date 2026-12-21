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
    public void Constructor_SinCambios_UsaElMarkupDeFabrica()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.PorcentajeGananciaPredeterminado.Should().Be(40m);
        ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica.Should().Be(40m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32.5)]
    [InlineData(1000)]
    public void CambiarPorcentajeGananciaPredeterminado_ValorEnRango_LoAsignaSinRedondearlo(double porcentaje)
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarPorcentajeGananciaPredeterminado((decimal)porcentaje);

        configuracion.PorcentajeGananciaPredeterminado.Should().Be((decimal)porcentaje);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1000.01)]
    public void CambiarPorcentajeGananciaPredeterminado_FueraDeRango_LanzaDomainExceptionSinCambiar(double porcentaje)
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarPorcentajeGananciaPredeterminado((decimal)porcentaje);

        accion.Should().Throw<DomainException>();
        configuracion.PorcentajeGananciaPredeterminado.Should().Be(40m);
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

    // ---------- Facturación opcional y datos del emisor (Módulo 5.5, VF-02, VF-14, VF-15) ----------

    private static readonly DateOnly Hoy = new(2026, 12, 1);

    [Fact]
    public void Constructor_SinCambios_SugiereSiempreFacturarYSinDatosDelEmisor()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SiempreFacturar);
        configuracion.RazonSocialEmisor.Should().BeNull();
        configuracion.DomicilioComercialEmisor.Should().BeNull();
        configuracion.IngresosBrutosEmisor.Should().BeNull();
        configuracion.InicioActividadesEmisor.Should().BeNull();
        configuracion.TieneDatosEmisorCompletos.Should().BeFalse();
    }

    [Fact]
    public void CambiarPoliticaFacturacion_PoliticaValida_LaAsigna()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarPoliticaFacturacion(PoliticaFacturacionEnum.SegunMedioDePago);

        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SegunMedioDePago);
    }

    [Fact]
    public void CambiarPoliticaFacturacion_PoliticaInvalida_LanzaDomainExceptionSinCambiar()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarPoliticaFacturacion((PoliticaFacturacionEnum)99);

        accion.Should().Throw<DomainException>();
        configuracion.PoliticaFacturacion.Should().Be(PoliticaFacturacionEnum.SiempreFacturar);
    }

    [Fact]
    public void CambiarDatosEmisor_DatosValidos_LosAsignaYQuedanCompletos()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarDatosEmisor("Librería Central S.R.L.", "Av. Corrientes 1234, CABA", "901-123456-7", new DateOnly(2018, 3, 1), Hoy);

        configuracion.RazonSocialEmisor.Should().Be("Librería Central S.R.L.");
        configuracion.DomicilioComercialEmisor.Should().Be("Av. Corrientes 1234, CABA");
        configuracion.IngresosBrutosEmisor.Should().Be("901-123456-7");
        configuracion.InicioActividadesEmisor.Should().Be(new DateOnly(2018, 3, 1));
        configuracion.TieneDatosEmisorCompletos.Should().BeTrue();
    }

    [Fact]
    public void CambiarDatosEmisor_ConEspaciosAlrededor_LosRecorta()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarDatosEmisor("  Librería Central  ", " Calle 1 ", " 123 ", Hoy, Hoy);

        configuracion.RazonSocialEmisor.Should().Be("Librería Central");
        configuracion.DomicilioComercialEmisor.Should().Be("Calle 1");
        configuracion.IngresosBrutosEmisor.Should().Be("123");
    }

    [Fact]
    public void CambiarDatosEmisor_InicioDeActividadesIgualAHoy_LoAcepta()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosEmisor("Razón", "Domicilio", "123", Hoy, Hoy);

        accion.Should().NotThrow();
    }

    [Fact]
    public void CambiarDatosEmisor_InicioDeActividadesFuturo_LanzaDomainExceptionSinCambiar()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosEmisor("Razón", "Domicilio", "123", Hoy.AddDays(1), Hoy);

        accion.Should().Throw<DomainException>().WithMessage("*futura*");
        configuracion.TieneDatosEmisorCompletos.Should().BeFalse();
    }

    [Theory]
    [InlineData("", "Domicilio", "123")]
    [InlineData("   ", "Domicilio", "123")]
    [InlineData("Razón", "", "123")]
    [InlineData("Razón", "   ", "123")]
    [InlineData("Razón", "Domicilio", "")]
    [InlineData("Razón", "Domicilio", "   ")]
    public void CambiarDatosEmisor_DatoVacio_LanzaDomainExceptionSinCambiar(string razonSocial, string domicilio, string ingresosBrutos)
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosEmisor(razonSocial, domicilio, ingresosBrutos, Hoy, Hoy);

        accion.Should().Throw<DomainException>().WithMessage("*obligatorio*");
        configuracion.RazonSocialEmisor.Should().BeNull();
    }

    [Fact]
    public void CambiarDatosEmisor_RazonSocialDe151Caracteres_LanzaDomainException()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosEmisor(new string('a', 151), "Domicilio", "123", Hoy, Hoy);

        accion.Should().Throw<DomainException>().WithMessage("*150*");
    }

    [Fact]
    public void CambiarDatosEmisor_DomicilioDe201Caracteres_LanzaDomainException()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosEmisor("Razón", new string('a', 201), "123", Hoy, Hoy);

        accion.Should().Throw<DomainException>().WithMessage("*200*");
    }

    [Fact]
    public void CambiarDatosEmisor_IngresosBrutosDe21Caracteres_LanzaDomainException()
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarDatosEmisor("Razón", "Domicilio", new string('1', 21), Hoy, Hoy);

        accion.Should().Throw<DomainException>().WithMessage("*20*");
    }

    [Fact]
    public void CambiarDatosEmisor_ConLosLargosMaximos_LosAcepta()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarDatosEmisor(new string('a', 150), new string('b', 200), new string('1', 20), Hoy, Hoy);

        configuracion.TieneDatosEmisorCompletos.Should().BeTrue();
    }

    [Fact]
    public void CambiarPerfilMonotributo_LetraValida_AsignaLaCategoria()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarPerfilMonotributo('D');

        configuracion.CategoriaMonotributoDeclarada.Should().Be('D');
        configuracion.TienePerfilMonotributo.Should().BeTrue();
    }

    [Fact]
    public void TienePerfilMonotributo_SinCargarElPerfil_EsFalso()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.TienePerfilMonotributo.Should().BeFalse();
        configuracion.CategoriaMonotributoDeclarada.Should().BeNull();
    }

    [Fact]
    public void CambiarPerfilMonotributo_LetraMinuscula_LaNormalizaAMayuscula()
    {
        var configuracion = new ConfiguracionComercial();

        configuracion.CambiarPerfilMonotributo('c');

        configuracion.CategoriaMonotributoDeclarada.Should().Be('C');
    }

    [Theory]
    [InlineData('L')]
    [InlineData('@')]
    [InlineData('1')]
    public void CambiarPerfilMonotributo_LetraFueraDeAaK_LanzaDomainExceptionSinCambiar(char letra)
    {
        var configuracion = new ConfiguracionComercial();

        var accion = () => configuracion.CambiarPerfilMonotributo(letra);

        accion.Should().Throw<DomainException>();
        configuracion.TienePerfilMonotributo.Should().BeFalse();
    }
}
