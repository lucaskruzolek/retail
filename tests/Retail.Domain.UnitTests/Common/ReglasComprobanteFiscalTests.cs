using FluentAssertions;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.UnitTests.TestData;
using Xunit;

namespace Retail.Domain.UnitTests.Common;

public class ReglasComprobanteFiscalTests
{
    private const decimal Tope = 417_288m;

    /// <summary>
    /// Simula un cliente Responsable Inscripto cargado con DNI (anterior a la invariante "un RI debe tener CUIT"),
    /// porque <see cref="Cliente.Crear"/> ya rechaza esa combinación.
    /// </summary>
    private static Cliente ClienteRiSinCuit()
    {
        var cliente = ClientesDePrueba.Crear(
            razonSocialONombre: "Ana Pérez",
            tipoDocumento: TipoDocumentoEnum.Dni,
            numeroDocumento: "30123456",
            condicionIva: CondicionIvaEnum.ConsumidorFinal);
        typeof(Cliente).GetProperty(nameof(cliente.CondicionIva))!
            .SetValue(cliente, CondicionIvaEnum.ResponsableInscripto);
        return cliente;
    }

    [Theory]
    [InlineData(CondicionFiscalEmisorEnum.Monotributo, CondicionIvaEnum.ConsumidorFinal, TipoComprobanteFiscalEnum.FacturaC)]
    [InlineData(CondicionFiscalEmisorEnum.Monotributo, CondicionIvaEnum.ResponsableInscripto, TipoComprobanteFiscalEnum.FacturaC)]
    [InlineData(CondicionFiscalEmisorEnum.Monotributo, CondicionIvaEnum.Monotributo, TipoComprobanteFiscalEnum.FacturaC)]
    [InlineData(CondicionFiscalEmisorEnum.Monotributo, CondicionIvaEnum.Exento, TipoComprobanteFiscalEnum.FacturaC)]
    [InlineData(CondicionFiscalEmisorEnum.ResponsableInscripto, CondicionIvaEnum.ResponsableInscripto, TipoComprobanteFiscalEnum.FacturaA)]
    [InlineData(CondicionFiscalEmisorEnum.ResponsableInscripto, CondicionIvaEnum.ConsumidorFinal, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(CondicionFiscalEmisorEnum.ResponsableInscripto, CondicionIvaEnum.Monotributo, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(CondicionFiscalEmisorEnum.ResponsableInscripto, CondicionIvaEnum.Exento, TipoComprobanteFiscalEnum.FacturaB)]
    public void DeterminarTipo_SegunEmisorYReceptor_DevuelveElTipoEsperado(
        CondicionFiscalEmisorEnum emisor,
        CondicionIvaEnum receptor,
        TipoComprobanteFiscalEnum esperado)
    {
        ReglasComprobanteFiscal.DeterminarTipo(emisor, receptor).Should().Be(esperado);
    }

    [Fact]
    public void DeterminarTipo_EmisorNoDefinido_LanzaDomainException()
    {
        var act = () => ReglasComprobanteFiscal.DeterminarTipo(
            (CondicionFiscalEmisorEnum)99, CondicionIvaEnum.ConsumidorFinal);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void DeterminarTipo_ReceptorNoDefinido_LanzaDomainException()
    {
        var act = () => ReglasComprobanteFiscal.DeterminarTipo(
            CondicionFiscalEmisorEnum.ResponsableInscripto, (CondicionIvaEnum)99);

        act.Should().Throw<DomainException>();
    }

    [Theory]
    [InlineData(TratamientoIvaEnum.Gravado21, 0.21)]
    [InlineData(TratamientoIvaEnum.Gravado10_5, 0.105)]
    [InlineData(TratamientoIvaEnum.Exento, 0)]
    public void PorcentajeIva_TratamientoDefinido_DevuelveLaFraccion(TratamientoIvaEnum tratamiento, double esperado)
    {
        ReglasComprobanteFiscal.PorcentajeIva(tratamiento).Should().Be((decimal)esperado);
    }

    [Fact]
    public void PorcentajeIva_TratamientoNoDefinido_LanzaDomainException()
    {
        var act = () => ReglasComprobanteFiscal.PorcentajeIva((TratamientoIvaEnum)99);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_SinClienteEnElTopeExacto_LanzaReceptorNoIdentificado()
    {
        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.Monotributo, Tope, Tope, null);

        var ex = act.Should().Throw<ReceptorNoIdentificadoException>().Which;
        ex.Total.Should().Be(Tope);
        ex.Tope.Should().Be(Tope);
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_SinClienteUnCentavoPorDebajoDelTope_NoLanza()
    {
        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.Monotributo, Tope - 0.01m, Tope, null);

        act.Should().NotThrow();
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_ClienteConDniSobreElTope_NoLanza()
    {
        var cliente = ClientesDePrueba.Crear(
            razonSocialONombre: "Ana Pérez",
            tipoDocumento: TipoDocumentoEnum.Dni,
            numeroDocumento: "30123456",
            condicionIva: CondicionIvaEnum.ConsumidorFinal);

        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.ResponsableInscripto, Tope * 2, Tope, cliente);

        act.Should().NotThrow();
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_EmisorRiConClienteRiConCuit_NoLanza()
    {
        var cliente = ClientesDePrueba.Crear(condicionIva: CondicionIvaEnum.ResponsableInscripto);

        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.ResponsableInscripto, 1000m, Tope, cliente);

        act.Should().NotThrow();
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_EmisorRiConClienteRiSinCuit_LanzaDomainException()
    {
        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.ResponsableInscripto, 1000m, Tope, ClienteRiSinCuit());

        act.Should().Throw<DomainException>().WithMessage("*CUIT*");
    }

    [Fact]
    public void ExigirIdentificacionDelReceptor_EmisorMonotributoConClienteRiSinCuit_NoLanza()
    {
        var act = () => ReglasComprobanteFiscal.ExigirIdentificacionDelReceptor(
            CondicionFiscalEmisorEnum.Monotributo, 1000m, Tope, ClienteRiSinCuit());

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(ReglasComprobanteFiscal.PuntoVentaMinimo)]
    [InlineData(ReglasComprobanteFiscal.PuntoVentaMaximo)]
    public void ExigirPuntoVenta_EnLosLimites_DevuelveElValor(int puntoVenta)
    {
        ReglasComprobanteFiscal.ExigirPuntoVenta(puntoVenta).Should().Be(puntoVenta);
    }

    [Theory]
    [InlineData(ReglasComprobanteFiscal.PuntoVentaMinimo - 1)]
    [InlineData(ReglasComprobanteFiscal.PuntoVentaMaximo + 1)]
    public void ExigirPuntoVenta_FueraDeRango_LanzaDomainException(int puntoVenta)
    {
        var act = () => ReglasComprobanteFiscal.ExigirPuntoVenta(puntoVenta);

        act.Should().Throw<DomainException>();
    }

    // ---------- SugerirFacturacion (Módulo 5.5, VF-03) ----------

    [Theory]
    [InlineData(MedioPagoEnum.Efectivo)]
    [InlineData(MedioPagoEnum.TransferenciaQr)]
    [InlineData(MedioPagoEnum.TarjetaDebito)]
    [InlineData(MedioPagoEnum.TarjetaCredito)]
    public void SugerirFacturacion_SiempreFacturar_SugiereFacturarConCualquierMedio(MedioPagoEnum medio)
    {
        ReglasComprobanteFiscal.SugerirFacturacion(
                PoliticaFacturacionEnum.SiempreFacturar,
                [medio],
                CondicionIvaEnum.ConsumidorFinal)
            .Should().BeTrue();
    }

    [Theory]
    [InlineData(PoliticaFacturacionEnum.SiempreFacturar, CondicionIvaEnum.ConsumidorFinal)]
    [InlineData(PoliticaFacturacionEnum.SegunMedioDePago, CondicionIvaEnum.ResponsableInscripto)]
    public void SugerirFacturacion_TodoEnCuentaCorriente_NoSugiereFacturarPorqueSeFacturaAlLiquidar(
        PoliticaFacturacionEnum politica,
        CondicionIvaEnum condicion)
    {
        ReglasComprobanteFiscal.SugerirFacturacion(politica, [MedioPagoEnum.CuentaCorriente], condicion).Should().BeFalse();
    }

    [Fact]
    public void SugerirFacturacion_SiempreFacturarSinMedios_SugiereFacturar()
    {
        ReglasComprobanteFiscal.SugerirFacturacion(PoliticaFacturacionEnum.SiempreFacturar, [], null)
            .Should().BeTrue();
    }

    [Theory]
    [InlineData(new[] { MedioPagoEnum.Efectivo }, false)]
    [InlineData(new[] { MedioPagoEnum.TransferenciaQr }, false)]
    [InlineData(new[] { MedioPagoEnum.Efectivo, MedioPagoEnum.TransferenciaQr }, false)]
    [InlineData(new[] { MedioPagoEnum.TarjetaDebito }, true)]
    [InlineData(new[] { MedioPagoEnum.TarjetaCredito }, true)]
    [InlineData(new[] { MedioPagoEnum.Efectivo, MedioPagoEnum.TarjetaDebito }, true)]
    [InlineData(new[] { MedioPagoEnum.TransferenciaQr, MedioPagoEnum.TarjetaCredito }, true)]
    [InlineData(new[] { MedioPagoEnum.CuentaCorriente }, false)]
    [InlineData(new[] { MedioPagoEnum.Efectivo, MedioPagoEnum.CuentaCorriente }, true)]
    public void SugerirFacturacion_SegunMedioDePago_SugiereSoloSiAlgunPagoNoEsEfectivoNiTransferencia(
        MedioPagoEnum[] medios,
        bool esperado)
    {
        ReglasComprobanteFiscal.SugerirFacturacion(
                PoliticaFacturacionEnum.SegunMedioDePago,
                medios,
                CondicionIvaEnum.ConsumidorFinal)
            .Should().Be(esperado);
    }

    [Theory]
    [InlineData(MedioPagoEnum.Efectivo)]
    [InlineData(MedioPagoEnum.TransferenciaQr)]
    public void SugerirFacturacion_ReceptorResponsableInscripto_SiempreSugiereFacturar(MedioPagoEnum medio)
    {
        ReglasComprobanteFiscal.SugerirFacturacion(
                PoliticaFacturacionEnum.SegunMedioDePago,
                [medio],
                CondicionIvaEnum.ResponsableInscripto)
            .Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(CondicionIvaEnum.ConsumidorFinal)]
    [InlineData(CondicionIvaEnum.Monotributo)]
    public void SugerirFacturacion_ReceptorQueNoEsResponsableInscripto_DependeDelMedio(CondicionIvaEnum? condicion)
    {
        ReglasComprobanteFiscal.SugerirFacturacion(
                PoliticaFacturacionEnum.SegunMedioDePago,
                [MedioPagoEnum.Efectivo],
                condicion)
            .Should().BeFalse();
    }

    [Theory]
    [InlineData(MedioPagoEnum.Efectivo, CondicionIvaEnum.ConsumidorFinal)]
    [InlineData(MedioPagoEnum.TarjetaCredito, CondicionIvaEnum.ConsumidorFinal)]
    [InlineData(MedioPagoEnum.CuentaCorriente, CondicionIvaEnum.ResponsableInscripto)]
    public void SugerirFacturacion_Manual_NuncaSugiereFacturar(MedioPagoEnum medio, CondicionIvaEnum condicion)
    {
        ReglasComprobanteFiscal.SugerirFacturacion(PoliticaFacturacionEnum.Manual, [medio], condicion)
            .Should().BeFalse();
    }

    [Fact]
    public void SugerirFacturacion_SegunMedioDePagoSinMedios_SugiereFacturarPorPrudencia()
    {
        ReglasComprobanteFiscal.SugerirFacturacion(PoliticaFacturacionEnum.SegunMedioDePago, [], null)
            .Should().BeTrue();
    }
}
