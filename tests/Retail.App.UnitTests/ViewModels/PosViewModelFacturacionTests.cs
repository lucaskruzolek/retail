using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.ViewModels.Ventas;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>
/// El POS frente a la facturación electrónica (FE-10, FE-11, FE-20, FE-21, FE-22): leyenda de espera, avisos del
/// resultado fiscal y errores previos a la confirmación.
/// </summary>
public class PosViewModelFacturacionTests
{
    private readonly IVentaService _ventaService = Substitute.For<IVentaService>();
    private readonly IVentaDialogService _dialogService = Substitute.For<IVentaDialogService>();
    private readonly List<PagoVentaDto> _pagos =
    [
        new() { MedioPago = MedioPagoEnum.Efectivo, Monto = 5000m, MontoRecibido = 5000m, Vuelto = 0m }
    ];

    public PosViewModelFacturacionTests()
    {
        var cajaService = Substitute.For<ICajaService>();
        cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>()).Returns(new TurnoCajaDto
        {
            IdTurno = 1,
            IdUsuario = 2,
            NombreUsuario = "cajero",
            FechaApertura = DateTime.UtcNow,
            SaldoInicial = 5000m,
            SaldoTeoricoEfectivo = 5000m,
            TotalVentasEfectivo = 0m,
            TotalIngresosEfectivo = 0m,
            TotalEgresosEfectivo = 0m,
            TotalVentasElectronicas = 0m,
            Estado = EstadoTurnoEnum.Abierto
        });
        _cajaService = cajaService;

        var session = Substitute.For<ICurrentUserSession>();
        session.IdUsuario.Returns(2);
        _session = session;

        _ventaService
            .VerificarTicketAsync(Arg.Any<IReadOnlyList<DetalleVentaDto>>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new VerificacionTicketDto { PreciosActualizados = [], Faltantes = [], ArticulosNoDisponibles = [] });
        _dialogService.MostrarCobroModalAsync(Arg.Any<decimal>(), Arg.Any<Retail.Application.DTOs.Clientes.ClienteDto?>(), Arg.Any<OpcionesFacturacionCobro>())
            .Returns(new ResultadoCobro(_pagos, true, true));
    }

    private readonly ICajaService _cajaService;
    private readonly ICurrentUserSession _session;

    private async Task<PosViewModel> CrearViewModelConTicketAsync(IConfiguracionComercialService? configuracion = null)
    {
        var viewModel = new PosViewModel(
            _ventaService,
            _cajaService,
            Substitute.For<IInventarioService>(),
            _session,
            _dialogService,
            Substitute.For<ICajaDialogService>(),
            Substitute.For<IPresupuestoService>(),
            Substitute.For<IPresupuestoDialogService>(),
            Substitute.For<IClienteService>(),
            Substitute.For<IListaService>(),
            Substitute.For<IListaDialogService>(),
            configuracionComercial: configuracion);
        await viewModel.CargarEstadoCajaAsync().WaitAsync(TimeSpan.FromSeconds(5));
        viewModel.AgregarArticuloAlTicket(new ArticuloVentaDto
        {
            IdArticulo = 1,
            Descripcion = "Libro",
            PrecioVenta = 5000m,
            StockActual = 10,
            EsServicio = false
        });
        return viewModel;
    }

    private VentaResponseDto Venta(DatosFiscalesTicketDto? datosFiscales)
    {
        return new VentaResponseDto
        {
            IdVenta = 123,
            IdTurno = 1,
            IdUsuario = 2,
            FechaHora = DateTime.UtcNow,
            Subtotal = 5000m,
            Descuento = 0m,
            Total = 5000m,
            Items = new List<DetalleVentaDto>(),
            Pagos = _pagos,
            DatosFiscales = datosFiscales
        };
    }

    private static DatosFiscalesTicketDto DatosFiscales(
        EstadoComprobanteFiscalEnum estado,
        string? cae = null,
        int? numero = null,
        string? motivo = null)
    {
        return new DatosFiscalesTicketDto
        {
            Comprobante = new ComprobanteFiscalDto
            {
                IdComprobante = 1,
                IdVenta = 123,
                TipoComprobante = TipoComprobanteFiscalEnum.FacturaB,
                PuntoVenta = 3,
                NumeroComprobante = numero,
                Estado = estado,
                ImporteTotal = 5000m,
                CantidadIntentos = 1,
                Cae = cae,
                MotivoUltimoError = motivo
            },
            CuitEmisor = "20111111112",
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            ReceptorCondicionIva = CondicionIvaEnum.ConsumidorFinal,
            IvaContenido = 867.77m
        };
    }

    private void RegistrarDevuelve(VentaResponseDto venta)
    {
        _ventaService.RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>()).Returns(venta);
    }

    [Fact]
    public async Task CobrarVentaAsync_SinDatosFiscales_VaciaElTicketYNoMuestraAvisoFiscal()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        RegistrarDevuelve(Venta(null));

        await viewModel.CobrarVentaAsync();

        viewModel.Items.Should().BeEmpty();
        viewModel.MostrarAvisoFiscal.Should().BeFalse();
    }

    [Fact]
    public async Task CobrarVentaAsync_ConFacturaAutorizada_MuestraTipoNumeroYCae()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        RegistrarDevuelve(Venta(DatosFiscales(EstadoComprobanteFiscalEnum.Autorizado, "74123456789012", 42)));

        await viewModel.CobrarVentaAsync();

        viewModel.Items.Should().BeEmpty();
        viewModel.MostrarAvisoFiscal.Should().BeTrue();
        viewModel.AvisoFiscalEsAdvertencia.Should().BeFalse();
        viewModel.AvisoFiscal.Should().Be("Factura B N.º 00003-00000042 · CAE 74123456789012");
    }

    [Theory]
    [InlineData(EstadoComprobanteFiscalEnum.PendienteDeEmision)]
    [InlineData(EstadoComprobanteFiscalEnum.Incierto)]
    public async Task CobrarVentaAsync_ConContingencia_AvisaSinBloquearYVaciaElTicket(EstadoComprobanteFiscalEnum estado)
    {
        var viewModel = await CrearViewModelConTicketAsync();
        RegistrarDevuelve(Venta(DatosFiscales(estado)));

        await viewModel.CobrarVentaAsync();

        viewModel.Items.Should().BeEmpty();
        viewModel.AvisoFiscalEsAdvertencia.Should().BeTrue();
        viewModel.AvisoFiscal.Should().Be(
            "La venta se registró. ARCA no respondió: se imprimió un comprobante no válido como factura " +
            "y la factura se emitirá desde la Consola Fiscal.");
        _dialogService.DidNotReceiveWithAnyArgs().MostrarAlerta(default!, default!);
        _dialogService.DidNotReceiveWithAnyArgs().MostrarError(default!, default!);
    }

    [Fact]
    public async Task CobrarVentaAsync_ConComprobanteRechazado_MuestraElMotivoYComoCorregirlo()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        RegistrarDevuelve(Venta(DatosFiscales(
            EstadoComprobanteFiscalEnum.Rechazado, motivo: "DocNro inválido.")));

        await viewModel.CobrarVentaAsync();

        viewModel.AvisoFiscalEsAdvertencia.Should().BeTrue();
        viewModel.AvisoFiscal.Should().Be(
            "ARCA rechazó el comprobante: DocNro inválido. Corrija los datos del cliente y reintente desde la Consola Fiscal.");
    }

    [Fact]
    public async Task CerrarAvisoFiscal_ConAvisoVisible_LoOculta()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        RegistrarDevuelve(Venta(DatosFiscales(EstadoComprobanteFiscalEnum.Incierto)));
        await viewModel.CobrarVentaAsync();

        viewModel.CerrarAvisoFiscalCommand.Execute(null);

        viewModel.MostrarAvisoFiscal.Should().BeFalse();
    }

    [Fact]
    public async Task CobrarVentaAsync_ConTerminalSinPuntoDeVenta_IndicaDondeAsignarloYConservaElTicket()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        _ventaService.RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TerminalSinPuntoVentaException("Caja 2"));

        await viewModel.CobrarVentaAsync();

        _dialogService.Received(1).MostrarAlerta(
            "Terminal sin punto de venta",
            "La terminal Caja 2 no tiene punto de venta fiscal asignado. " +
            "Un Gerente debe asignarlo en Ajustes > Facturación electrónica.");
        viewModel.Items.Should().HaveCount(1);
        viewModel.MostrarAvisoFiscal.Should().BeFalse();
    }

    [Fact]
    public async Task CobrarVentaAsync_ConTotalQueAlcanzaElTopeSinCliente_PideIdentificarloYConservaElTicket()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        _ventaService.RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ReceptorNoIdentificadoException(10_000_000m, 10_000_000m));

        await viewModel.CobrarVentaAsync();

        _dialogService.Received(1).MostrarAlerta(
            "Identifique al cliente",
            Arg.Is<string>(m => m.Contains("Seleccione un cliente") && m.Contains("F4") && m.Contains("10.000.000,00")));
        viewModel.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task CobrarVentaAsync_ConClienteResponsableInscriptoSinCuit_MuestraElMensajeDelDominioYConservaElTicket()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        _ventaService.RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("El cliente es Responsable Inscripto y no tiene CUIT. Complete el CUIT del cliente."));

        await viewModel.CobrarVentaAsync();

        _dialogService.Received(1).MostrarAlerta(
            "Venta no registrada",
            "El cliente es Responsable Inscripto y no tiene CUIT. Complete el CUIT del cliente.");
        viewModel.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task CobrarVentaAsync_MientrasEsperaAArca_MuestraLasLeyendasYLasLimpiaAlTerminar()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        viewModel.EsperaTextoAutorizacion = TimeSpan.FromMilliseconds(30);
        var respuesta = new TaskCompletionSource<VentaResponseDto>();
        _ventaService.RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>())
            .Returns(_ => respuesta.Task);

        var cobro = viewModel.CobrarVentaCommand.ExecuteAsync(null);
        await EsperarAsync(() => viewModel.TextoCobroEnCurso == "Registrando venta…");
        await EsperarAsync(() => viewModel.TextoCobroEnCurso == "Autorizando con ARCA…");
        viewModel.IsBusy.Should().BeTrue();

        respuesta.SetResult(Venta(null));
        await cobro.WaitAsync(TimeSpan.FromSeconds(5));

        viewModel.TextoCobroEnCurso.Should().BeEmpty();
        viewModel.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task CobrarVentaCommand_ConUnCobroEnCurso_NoPermiteUnSegundoCobro()
    {
        var viewModel = await CrearViewModelConTicketAsync();
        var respuesta = new TaskCompletionSource<VentaResponseDto>();
        _ventaService.RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>())
            .Returns(_ => respuesta.Task);

        var cobro = viewModel.CobrarVentaCommand.ExecuteAsync(null);
        await EsperarAsync(() => viewModel.TextoCobroEnCurso.Length > 0);

        // El botón y el atajo de teclado consultan CanExecute antes de ejecutar: esa es la barrera contra el doble
        // cobro. ExecuteAsync no la consulta, por eso no se invoca aquí (arrancaría un segundo cobro real).
        viewModel.CobrarVentaCommand.CanExecute(null).Should().BeFalse();

        respuesta.SetResult(Venta(null));
        await cobro.WaitAsync(TimeSpan.FromSeconds(5));
        await _ventaService.Received(1).RegistrarVentaAsync(Arg.Any<CrearVentaDto>(), Arg.Any<CancellationToken>());
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion())
        {
            if (DateTime.UtcNow > limite)
            {
                throw new TimeoutException("La condición esperada no se cumplió a tiempo.");
            }

            await Task.Delay(10);
        }
    }

    private static IConfiguracionComercialService ConfiguracionConFacturacion(
        bool activa,
        PoliticaFacturacionEnum politica = PoliticaFacturacionEnum.SegunMedioDePago)
    {
        var configuracion = Substitute.For<IConfiguracionComercialService>();
        configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(new DatosFiscalesComercioDto
        {
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            CuitEmisor = activa ? "20111111112" : null,
            TopeConsumidorFinalAnonimo = 417288m,
            PoliticaFacturacion = politica
        });
        return configuracion;
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task CobrarVentaAsync_ConElResultadoDelModal_EnviaImprimirTicketYFacturarAlServicio(bool imprimir, bool facturar)
    {
        var viewModel = await CrearViewModelConTicketAsync(ConfiguracionConFacturacion(activa: true));
        _dialogService.MostrarCobroModalAsync(
                Arg.Any<decimal>(),
                Arg.Any<Retail.Application.DTOs.Clientes.ClienteDto?>(),
                Arg.Any<OpcionesFacturacionCobro>())
            .Returns(new ResultadoCobro(_pagos, imprimir, facturar));
        RegistrarDevuelve(Venta(null));

        await viewModel.CobrarVentaAsync();

        await _ventaService.Received(1).RegistrarVentaAsync(
            Arg.Is<CrearVentaDto>(dto => dto.ImprimirTicket == imprimir && dto.Facturar == facturar),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CobrarVentaAsync_ConLaConfiguracionLeida_PasaAlModalLaFacturacionActivaYLaPolitica()
    {
        var viewModel = await CrearViewModelConTicketAsync(ConfiguracionConFacturacion(activa: true));
        RegistrarDevuelve(Venta(null));

        await viewModel.CobrarVentaAsync();

        await _dialogService.Received(1).MostrarCobroModalAsync(
            Arg.Any<decimal>(),
            Arg.Any<Retail.Application.DTOs.Clientes.ClienteDto?>(),
            new OpcionesFacturacionCobro(true, PoliticaFacturacionEnum.SegunMedioDePago));
    }

    [Fact]
    public async Task CobrarVentaAsync_SinCuitCargado_PasaAlModalLaFacturacionInactiva()
    {
        var viewModel = await CrearViewModelConTicketAsync(ConfiguracionConFacturacion(activa: false));
        RegistrarDevuelve(Venta(null));

        await viewModel.CobrarVentaAsync();

        await _dialogService.Received(1).MostrarCobroModalAsync(
            Arg.Any<decimal>(),
            Arg.Any<Retail.Application.DTOs.Clientes.ClienteDto?>(),
            Arg.Is<OpcionesFacturacionCobro>(o => !o.FacturacionActiva));
    }

    [Fact]
    public async Task CobrarVentaAsync_SiFallaLaLecturaDeLaConfiguracion_CobraIgualFacturandoComoAntes()
    {
        var configuracion = Substitute.For<IConfiguracionComercialService>();
        configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("Sin conexión con la base."));
        var viewModel = await CrearViewModelConTicketAsync(configuracion);
        RegistrarDevuelve(Venta(null));

        await viewModel.CobrarVentaAsync();

        await _ventaService.Received(1).RegistrarVentaAsync(
            Arg.Is<CrearVentaDto>(dto => dto.Facturar && dto.ImprimirTicket),
            Arg.Any<CancellationToken>());
        viewModel.Items.Should().BeEmpty();
        _dialogService.DidNotReceiveWithAnyArgs().MostrarError(default!, default!);
    }
}
