using FluentAssertions;
using Retail.App.Services;
using Retail.App.ViewModels.Ventas;
using Retail.Application.DTOs.Clientes;
using Retail.Domain.Enums;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>El check <i>Facturar</i> del modal de cobro (Módulo 5.5, VF-03, VF-04, VF-05).</summary>
public class CobroModalViewModelFacturacionTests
{
    private static readonly OpcionesFacturacionCobro SiempreFacturar = new(true, PoliticaFacturacionEnum.SiempreFacturar);

    private static readonly OpcionesFacturacionCobro SegunMedioDePago = new(true, PoliticaFacturacionEnum.SegunMedioDePago);

    private static ClienteDto CrearCliente(CondicionIvaEnum condicionIva, bool cuentaCorriente = false)
    {
        return new ClienteDto
        {
            IdCliente = 1,
            RazonSocialONombre = "Cliente de prueba",
            TipoDocumento = condicionIva == CondicionIvaEnum.ResponsableInscripto ? TipoDocumentoEnum.Cuit : TipoDocumentoEnum.Dni,
            NumeroDocumento = "30123456789",
            CondicionIva = condicionIva,
            TieneCuentaCorriente = cuentaCorriente,
            LimiteCredito = cuentaCorriente ? 100000m : 0m,
            SaldoCuentaCorriente = 0m
        };
    }

    [Fact]
    public void Facturar_ConPoliticaManual_RespetaElCheckDelCajeroAlCambiarElMedio()
    {
        var viewModel = new CobroModalViewModel(10000m, null, new OpcionesFacturacionCobro(true, PoliticaFacturacionEnum.Manual));

        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaCredito;
        viewModel.Facturar.Should().BeFalse();

        viewModel.Facturar = true;
        viewModel.MedioPagoSeleccionado = MedioPagoEnum.Efectivo;
        viewModel.Facturar.Should().BeTrue();
    }

    [Fact]
    public void Facturar_ConPoliticaSiempreFacturar_QuedaMarcado()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SiempreFacturar);

        viewModel.MostrarFacturar.Should().BeTrue();
        viewModel.Facturar.Should().BeTrue();
    }

    [Fact]
    public void Facturar_SegunMedioDePagoYSoloEfectivo_QuedaDesmarcado()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SegunMedioDePago);

        viewModel.Facturar.Should().BeFalse();
    }

    [Fact]
    public void Facturar_SegunMedioDePagoYTarjetaSeleccionada_QuedaMarcado()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SegunMedioDePago);

        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaDebito;

        viewModel.Facturar.Should().BeTrue();
    }

    [Fact]
    public void Facturar_SegunMedioDePagoConEfectivoYTarjeta_QuedaMarcado()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SegunMedioDePago);

        viewModel.Monto = 4000m;
        viewModel.ConfirmarPagoActual();
        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaCredito;
        viewModel.ConfirmarPagoActual();

        viewModel.PagosImputados.Should().HaveCount(2);
        viewModel.Facturar.Should().BeTrue();
    }

    [Fact]
    public void Facturar_TodoEnCuentaCorriente_QuedaDesmarcadoPorqueSeFacturaAlLiquidar()
    {
        var viewModel = new CobroModalViewModel(10000m, CrearCliente(CondicionIvaEnum.ConsumidorFinal, cuentaCorriente: true), SegunMedioDePago);

        viewModel.MedioPagoSeleccionado = MedioPagoEnum.CuentaCorriente;

        viewModel.Facturar.Should().BeFalse();
    }

    [Fact]
    public void Facturar_SegunMedioDePagoYClienteResponsableInscripto_QuedaMarcadoAunConEfectivo()
    {
        var viewModel = new CobroModalViewModel(10000m, CrearCliente(CondicionIvaEnum.ResponsableInscripto), SegunMedioDePago);

        viewModel.MedioPagoSeleccionado.Should().Be(MedioPagoEnum.Efectivo);
        viewModel.Facturar.Should().BeTrue();
    }

    [Fact]
    public void Facturar_ConFacturacionInactiva_NoSeMuestraYQuedaEnFalse()
    {
        var viewModel = new CobroModalViewModel(10000m, null, OpcionesFacturacionCobro.Inactiva);

        viewModel.MostrarFacturar.Should().BeFalse();
        viewModel.Facturar.Should().BeFalse();

        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaCredito;

        viewModel.Facturar.Should().BeFalse("sin facturación activa el check no se sugiere nunca");
    }

    [Fact]
    public void Constructor_SinOpciones_EquivaleAFacturacionInactiva()
    {
        var viewModel = new CobroModalViewModel(10000m, null);

        viewModel.MostrarFacturar.Should().BeFalse();
        viewModel.Facturar.Should().BeFalse();
    }

    [Fact]
    public void Facturar_DesmarcadoPorElCajeroYLuegoPagoConTarjeta_SigueDesmarcado()
    {
        // VF-05: el cajero decidió; la sugerencia no vuelve a pisar su elección.
        var viewModel = new CobroModalViewModel(10000m, null, SegunMedioDePago);
        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaDebito;
        viewModel.Facturar.Should().BeTrue();

        viewModel.Facturar = false;
        viewModel.Monto = 4000m;
        viewModel.ConfirmarPagoActual();
        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaCredito;

        viewModel.Facturar.Should().BeFalse();
    }

    [Fact]
    public void Facturar_MarcadoPorElCajeroConEfectivo_SigueMarcadoAlQuitarElPagoConTarjeta()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SegunMedioDePago);
        viewModel.Facturar = true;

        viewModel.MedioPagoSeleccionado = MedioPagoEnum.Efectivo;
        viewModel.Monto = 4000m;
        viewModel.ConfirmarPagoActual();

        viewModel.Facturar.Should().BeTrue();
    }

    [Fact]
    public void Facturar_SinTocarYSeQuitaElPagoConTarjeta_VuelveASugerirDesmarcado()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SegunMedioDePago);
        viewModel.MedioPagoSeleccionado = MedioPagoEnum.TarjetaDebito;
        viewModel.Monto = 4000m;
        viewModel.ConfirmarPagoActual();
        viewModel.Facturar.Should().BeTrue();

        viewModel.RemoverPago(viewModel.PagosImputados[0]);
        viewModel.MedioPagoSeleccionado = MedioPagoEnum.Efectivo;

        viewModel.Facturar.Should().BeFalse();
    }

    [Fact]
    public void ImprimirTicket_PorDefecto_EstaMarcado()
    {
        var viewModel = new CobroModalViewModel(10000m, null, SiempreFacturar);

        viewModel.ImprimirTicket.Should().BeTrue();
    }
}
