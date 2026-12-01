using System.IO;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.ViewModels.Ventas;
using Retail.App.Views.Pages;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

/// <summary>Pantalla Ventas (IU-15, módulo 5.5): consulta, filtros por rol y acciones de cada fila.</summary>
public class VentasViewModelTests : IDisposable
{
    private const int IdActor = 7;

    private readonly IVentaConsultaService _consulta = Substitute.For<IVentaConsultaService>();
    private readonly IFiscalService _fiscal = Substitute.For<IFiscalService>();
    private readonly IVentaService _ventas = Substitute.For<IVentaService>();
    private readonly IConfiguracionComercialService _configuracion = Substitute.For<IConfiguracionComercialService>();
    private readonly IExportadorFacturaPdf _exportador = Substitute.For<IExportadorFacturaPdf>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly IVentaDialogService _dialogo = Substitute.For<IVentaDialogService>();
    private readonly INavigationService _navegacion = Substitute.For<INavigationService>();
    private readonly List<VentasViewModel> _creados = [];

    public VentasViewModelTests()
    {
        _sesion.IdUsuario.Returns(IdActor);
        _sesion.EsGerente.Returns(true);
        PrepararConfiguracion(cuit: "20123456786");
        PrepararListado(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
    }

    public void Dispose()
    {
        foreach (var viewModel in _creados)
        {
            viewModel.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    // ------------------------------------------------------------------ //
    // Datos de prueba                                                     //
    // ------------------------------------------------------------------ //

    private VentasViewModel CrearViewModel()
    {
        var viewModel = new VentasViewModel(
            _consulta,
            _fiscal,
            _ventas,
            _configuracion,
            _exportador,
            _sesion,
            _dialogo,
            _navegacion,
            TimeProvider.System,
            NullLogger<VentasViewModel>.Instance);
        _creados.Add(viewModel);
        return viewModel;
    }

    private void PrepararConfiguracion(string? cuit)
    {
        _configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(new DatosFiscalesComercioDto
        {
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            CuitEmisor = cuit,
            TopeConsumidorFinalAnonimo = 417288m
        });
    }

    private void PrepararListado(params VentaFilaDto[] ventas)
    {
        _consulta
            .ListarAsync(Arg.Any<int>(), Arg.Any<ConsultaVentasDto>(), Arg.Any<CancellationToken>())
            .Returns(new VentasPaginadasDto { Items = ventas, Total = ventas.Length });
    }

    private static VentaFilaDto Venta(int id, EstadoFiscalVentaEnum estado)
    {
        var autorizada = estado == EstadoFiscalVentaEnum.Autorizada;

        return new VentaFilaDto
        {
            IdVenta = id,
            Fecha = new DateTime(2026, 11, 30, 18, 42, 0, DateTimeKind.Utc),
            Cliente = "Marcela Benítez",
            Total = 8700m,
            Medios = [MedioPagoEnum.Efectivo, MedioPagoEnum.TarjetaDebito],
            EstadoFiscal = estado,
            TipoComprobante = autorizada ? TipoComprobanteFiscalEnum.FacturaB : null,
            NumeroComprobanteFormateado = autorizada ? "00003-00000127" : null,
            Cae = autorizada ? "74123456789012" : null,
            IdTurno = 118
        };
    }

    private static ComprobanteFiscalDto Comprobante(EstadoComprobanteFiscalEnum estado)
    {
        return new ComprobanteFiscalDto
        {
            IdComprobante = 1,
            IdVenta = 5240,
            TipoComprobante = TipoComprobanteFiscalEnum.FacturaB,
            PuntoVenta = 3,
            NumeroComprobante = estado == EstadoComprobanteFiscalEnum.Autorizado ? 127 : null,
            Estado = estado,
            Cae = estado == EstadoComprobanteFiscalEnum.Autorizado ? "74123456789012" : null,
            ImporteTotal = 8700m,
            CantidadIntentos = 1
        };
    }

    private static FacturaPdfDto FacturaPdf()
    {
        var comprobante = Comprobante(EstadoComprobanteFiscalEnum.Autorizado);

        return new FacturaPdfDto
        {
            Emisor = new EmisorFacturaDto
            {
                RazonSocial = "Librería Retail S.R.L.",
                DomicilioComercial = "Av. Siempreviva 742, Rosario",
                Cuit = "30112233449",
                CondicionFiscal = CondicionFiscalEmisorEnum.ResponsableInscripto,
                IngresosBrutos = "901-123456-7",
                InicioActividades = new DateOnly(2015, 3, 1)
            },
            Comprobante = comprobante,
            Receptor = new ReceptorFacturaDto { Nombre = "Consumidor Final", CondicionIva = CondicionIvaEnum.ConsumidorFinal },
            CondicionVenta = CondicionVentaFacturaEnum.Contado,
            Renglones = [],
            Subtotal = 8700m,
            Descuento = 0m,
            Total = 8700m,
            ImporteNetoGravado = 7190.08m,
            ImporteExento = 0m,
            ImporteIva = 1509.92m,
            Alicuotas = [],
            DatosQr = new DatosFiscalesTicketDto
            {
                Comprobante = comprobante,
                CuitEmisor = "30112233449",
                CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
                ReceptorCondicionIva = CondicionIvaEnum.ConsumidorFinal,
                IvaContenido = 1509.92m
            }
        };
    }

    private static ClienteDto Cliente(int id)
    {
        return new ClienteDto
        {
            IdCliente = id,
            RazonSocialONombre = "Papelera San Martín S.R.L.",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30711111114",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m,
            SaldoCuentaCorriente = 0m
        };
    }

    private async Task<(VentasViewModel ViewModel, VentaFilaViewModel Fila)> CargadoConAsync(VentaFilaDto venta)
    {
        PrepararListado(venta);
        var viewModel = CrearViewModel();
        await viewModel.InicializarAsync();
        return (viewModel, viewModel.Ventas.Single());
    }

    // ------------------------------------------------------------------ //
    // Carga y filas                                                       //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task InicializarAsync_Gerente_ConsultaConElActorYMuestraLasFilas()
    {
        // Arrange
        PrepararListado(Venta(5240, EstadoFiscalVentaEnum.NoFacturada), Venta(5236, EstadoFiscalVentaEnum.Rechazada));
        var viewModel = CrearViewModel();

        // Act
        await viewModel.InicializarAsync();

        // Assert
        viewModel.Ventas.Select(v => v.IdVenta).Should().Equal(5240, 5236);
        viewModel.TotalRegistros.Should().Be(2);
        viewModel.IsBusy.Should().BeFalse();
        await _consulta.Received(1).ListarAsync(IdActor, Arg.Any<ConsultaVentasDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InicializarAsync_ConsultaConError_MuestraElMensajeYNoFilas()
    {
        // Arrange
        _consulta
            .ListarAsync(Arg.Any<int>(), Arg.Any<ConsultaVentasDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("sin base"));
        var viewModel = CrearViewModel();

        // Act
        await viewModel.InicializarAsync();

        // Assert
        viewModel.TieneMensajeError.Should().BeTrue();
        viewModel.Ventas.Should().BeEmpty();
        viewModel.EstaVacio.Should().BeFalse("un error no es lo mismo que no tener ventas");
    }

    [Fact]
    public async Task InicializarAsync_SinVentas_MuestraElEstadoVacio()
    {
        // Arrange
        PrepararListado();
        var viewModel = CrearViewModel();

        // Act
        await viewModel.InicializarAsync();

        // Assert
        viewModel.EstaVacio.Should().BeTrue();
    }

    [Theory]
    [InlineData(EstadoFiscalVentaEnum.NoFacturada, true, true, true, false, false)]
    [InlineData(EstadoFiscalVentaEnum.NoFacturada, false, true, false, false, false)]
    [InlineData(EstadoFiscalVentaEnum.Pendiente, true, true, false, false, true)]
    [InlineData(EstadoFiscalVentaEnum.Incierta, true, true, false, false, true)]
    [InlineData(EstadoFiscalVentaEnum.Rechazada, true, true, false, false, true)]
    [InlineData(EstadoFiscalVentaEnum.Rechazada, true, false, false, false, false)]
    [InlineData(EstadoFiscalVentaEnum.Autorizada, true, true, false, true, false)]
    [InlineData(EstadoFiscalVentaEnum.Autorizada, false, false, false, true, false)]
    public void Fila_SegunEstadoFacturacionYRol_HabilitaLasAccionesCorrespondientes(
        EstadoFiscalVentaEnum estado,
        bool facturacionActiva,
        bool esGerente,
        bool puedeFacturar,
        bool puedeDescargar,
        bool puedeVerEnConsola)
    {
        // Arrange & Act
        var fila = new VentaFilaViewModel(Venta(1, estado), facturacionActiva, esGerente);

        // Assert
        fila.PuedeFacturar.Should().Be(puedeFacturar);
        fila.PuedeDescargarFactura.Should().Be(puedeDescargar);
        fila.PuedeVerEnConsola.Should().Be(puedeVerEnConsola);
    }

    [Fact]
    public void Fila_Autorizada_MuestraTipoYNumeroDeLaFacturaYSuNombreDeArchivo()
    {
        // Arrange & Act
        var fila = new VentaFilaViewModel(Venta(5210, EstadoFiscalVentaEnum.Autorizada), facturacionActiva: true, esGerente: true);

        // Assert
        fila.EstadoTexto.Should().Be("Factura B 00003-00000127");
        fila.NombreArchivoFactura.Should().Be("Factura B 00003-00000127.pdf");
        fila.MediosTexto.Should().Be("Efectivo, Tarjeta de débito");
    }

    [Fact]
    public async Task InicializarAsync_FacturacionInactiva_NoOfreceFacturarUnaVentaSinFactura()
    {
        // Arrange
        PrepararConfiguracion(cuit: null);
        var viewModel = CrearViewModel();

        // Act
        await viewModel.InicializarAsync();

        // Assert
        viewModel.Ventas.Single().PuedeFacturar.Should().BeFalse();
    }

    // ------------------------------------------------------------------ //
    // Rol y filtros                                                       //
    // ------------------------------------------------------------------ //

    [Fact]
    public void Cajero_NoVeElFiltroDeFechasYVeElTextoDelTurnoAbierto()
    {
        // Arrange
        _sesion.EsGerente.Returns(false);

        // Act
        var viewModel = CrearViewModel();

        // Assert
        viewModel.PuedeFiltrarPorFecha.Should().BeFalse();
        viewModel.MostrarAlcance.Should().BeTrue();
        viewModel.TextoAlcance.Should().Be("Ventas del turno abierto");
    }

    [Fact]
    public void Gerente_VeElFiltroDeFechasYNingunTextoDeAlcance()
    {
        // Arrange & Act
        var viewModel = CrearViewModel();

        // Assert
        viewModel.PuedeFiltrarPorFecha.Should().BeTrue();
        viewModel.MostrarAlcance.Should().BeFalse();
    }

    [Fact]
    public void ArmarConsulta_Cajero_NoEnviaFechasAunqueElFiltroTengaUnRango()
    {
        // Arrange
        _sesion.EsGerente.Returns(false);
        var viewModel = CrearViewModel();
        viewModel.FiltroFecha.EstablecerRango(new DateTime(2026, 11, 1), new DateTime(2026, 11, 30));

        // Act
        var consulta = viewModel.ArmarConsulta();

        // Assert
        consulta.Desde.Should().BeNull();
        consulta.Hasta.Should().BeNull();
    }

    [Fact]
    public void ArmarConsulta_Gerente_EnviaElRangoDeFechasYElNumeroDeVenta()
    {
        // Arrange
        var viewModel = CrearViewModel();
        viewModel.FiltroFecha.EstablecerRango(new DateTime(2026, 11, 1), new DateTime(2026, 11, 30));
        viewModel.FiltrarPorNumeroVenta(5231);

        // Act
        var consulta = viewModel.ArmarConsulta();

        // Assert
        consulta.Desde.Should().Be(new DateOnly(2026, 11, 1));
        consulta.Hasta.Should().Be(new DateOnly(2026, 11, 30));
        consulta.NumeroVenta.Should().Be(5231);
    }

    [Fact]
    public void ArmarConsulta_BusquedaQueNoEsUnNumero_NoFiltraPorNumero()
    {
        // Arrange
        var viewModel = CrearViewModel();
        viewModel.FiltrarPorNumeroVenta(1);
        viewModel.TextoBusqueda = "abc";

        // Act
        var consulta = viewModel.ArmarConsulta();

        // Assert
        consulta.NumeroVenta.Should().BeNull();
    }

    [Fact]
    public async Task FiltrarPorTurno_ConsultaLasVentasDeEseTurno()
    {
        // Arrange
        var viewModel = CrearViewModel();
        viewModel.FiltrarPorTurno(118);

        // Act
        await viewModel.InicializarAsync();

        // Assert
        viewModel.TextoAlcance.Should().Be("Ventas del turno 118");
        await _consulta.Received().ListarAsync(IdActor, Arg.Is<ConsultaVentasDto>(c => c.IdTurno == 118), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltrarPorNumeroVenta_ConsultaSoloEsaVentaSinConsultarAntesDeMostrarse()
    {
        // Arrange
        var viewModel = CrearViewModel();

        // Act
        viewModel.FiltrarPorNumeroVenta(5231);
        await _consulta.DidNotReceive().ListarAsync(Arg.Any<int>(), Arg.Any<ConsultaVentasDto>(), Arg.Any<CancellationToken>());
        await viewModel.InicializarAsync();

        // Assert
        viewModel.TextoBusqueda.Should().Be("5231");
        await _consulta.Received(1).ListarAsync(IdActor, Arg.Is<ConsultaVentasDto>(c => c.NumeroVenta == 5231), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltroEstado_ConNoFacturadaAplicada_ConsultaConEseEstado()
    {
        // Arrange
        var viewModel = CrearViewModel();
        await viewModel.InicializarAsync();
        _consulta.ClearReceivedCalls();
        viewModel.FiltroEstado.Grupos.SelectMany(g => g.Opciones).Single(o => o.Id == (int)EstadoFiscalVentaEnum.NoFacturada).Seleccionada = true;

        // Act
        viewModel.FiltroEstado.AplicarCommand.Execute(null);
        await Task.Delay(200);

        // Assert
        await _consulta.Received().ListarAsync(
            IdActor,
            Arg.Is<ConsultaVentasDto>(c => c.Estados.Count == 1 && c.Estados[0] == EstadoFiscalVentaEnum.NoFacturada),
            Arg.Any<CancellationToken>());
    }

    // ------------------------------------------------------------------ //
    // Facturar                                                            //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task Facturar_SinCambiarElReceptor_LlamaConReceptorNulo()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(Comprobante(EstadoComprobanteFiscalEnum.Autorizado));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        await _fiscal.Received(1).FacturarVentaAsync(IdActor, 5240, null, Arg.Any<CancellationToken>());
        await _dialogo.DidNotReceive().MostrarSeleccionarClienteModalAsync(Arg.Any<ClienteDto?>());
    }

    [Fact]
    public async Task Facturar_Autorizada_MuestraElTipoElNumeroYElCae()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(Comprobante(EstadoComprobanteFiscalEnum.Autorizado));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.Contains("Factura B 00003-00000127") && m.Contains("74123456789012")),
            TipoAvisoFlotanteEnum.Exito,
            Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task Facturar_CambiandoElReceptor_LlamaConElClienteElegido()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false, true);
        _dialogo.MostrarSeleccionarClienteModalAsync(Arg.Any<ClienteDto?>()).Returns(Cliente(33));
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(Comprobante(EstadoComprobanteFiscalEnum.Autorizado));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        await _fiscal.Received(1).FacturarVentaAsync(IdActor, 5240, 33, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Facturar_ElUsuarioCancela_NoLlamaAlServicio()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        await _fiscal.DidNotReceive().FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Facturar_ElSelectorSeCancela_NoLlamaAlServicio()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false, true);
        _dialogo.MostrarSeleccionarClienteModalAsync(Arg.Any<ClienteDto?>()).Returns((ClienteDto?)null);

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        await _fiscal.DidNotReceive().FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(EstadoComprobanteFiscalEnum.PendienteDeEmision)]
    [InlineData(EstadoComprobanteFiscalEnum.Incierto)]
    [InlineData(EstadoComprobanteFiscalEnum.Rechazado)]
    public async Task Facturar_ResultadoNoAutorizado_AvisaQueSeResuelveEnLaConsolaFiscal(EstadoComprobanteFiscalEnum estado)
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(Comprobante(estado));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta(
            "Factura pendiente",
            Arg.Is<string>(m => m.Contains("quedó con la factura pendiente") && m.Contains("Consola fiscal")));
        _dialogo.DidNotReceiveWithAnyArgs().MostrarAviso(default!, default, default);
    }

    [Fact]
    public async Task Facturar_DomainException_MuestraLaAlertaConSuMensajeYRecargaLaGrilla()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("La venta ya tiene comprobante."));
        _consulta.ClearReceivedCalls();

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta(Arg.Any<string>(), "La venta ya tiene comprobante.");
        await _consulta.Received(1).ListarAsync(Arg.Any<int>(), Arg.Any<ConsultaVentasDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Facturar_OperacionNoAutorizada_MuestraLaAlertaConSuMensaje()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperacionNoAutorizadaException("La venta es de otro turno."));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta(Arg.Any<string>(), "La venta es de otro turno.");
    }

    [Fact]
    public async Task Facturar_TerminalSinPuntoDeVenta_ExplicaDondeAsignarlo()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TerminalSinPuntoVentaException("Caja 2"));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta(
            "Terminal sin punto de venta",
            Arg.Is<string>(m => m.Contains("Caja 2") && m.Contains("Ajustes")));
    }

    [Fact]
    public async Task Facturar_ReceptorNoIdentificado_PideElegirUnCliente()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _dialogo.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _fiscal
            .FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ReceptorNoIdentificadoException(500000m, 417288m));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta("Identifique al cliente", Arg.Is<string>(m => m.Contains("elija un cliente")));
    }

    [Fact]
    public async Task Facturar_FilaQueNoSePuedeFacturar_NoHaceNada()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5210, EstadoFiscalVentaEnum.Autorizada));

        // Act
        await viewModel.FacturarCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.DidNotReceive().Confirmar(Arg.Any<string>(), Arg.Any<string>());
        await _fiscal.DidNotReceive().FacturarVentaAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
    }

    // ------------------------------------------------------------------ //
    // Descargar la factura en PDF                                         //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task DescargarFactura_ConRuta_PideLaRutaYExportaElPdf()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5210, EstadoFiscalVentaEnum.Autorizada));
        var factura = FacturaPdf();
        _fiscal.ObtenerFacturaPdfAsync(IdActor, 5210, Arg.Any<CancellationToken>()).Returns(factura);
        _dialogo.ElegirRutaFacturaPdf("Factura B 00003-00000127.pdf").Returns(@"C:\Facturas\factura.pdf");

        // Act
        await viewModel.DescargarFacturaCommand.ExecuteAsync(fila);

        // Assert
        await _exportador.Received(1).ExportarAsync(factura, @"C:\Facturas\factura.pdf", Arg.Any<CancellationToken>());
        _dialogo.Received(1).MostrarAviso(Arg.Is<string>(m => m.Contains(@"C:\Facturas\factura.pdf")), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task DescargarFactura_SinRuta_NoExporta()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5210, EstadoFiscalVentaEnum.Autorizada));
        _fiscal.ObtenerFacturaPdfAsync(IdActor, 5210, Arg.Any<CancellationToken>()).Returns(FacturaPdf());
        _dialogo.ElegirRutaFacturaPdf(Arg.Any<string>()).Returns((string?)null);

        // Act
        await viewModel.DescargarFacturaCommand.ExecuteAsync(fila);

        // Assert
        await _exportador.DidNotReceive().ExportarAsync(Arg.Any<FacturaPdfDto>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DescargarFactura_FaltanLosDatosDelEmisor_MuestraElMensajeYNoPideRuta()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5210, EstadoFiscalVentaEnum.Autorizada));
        _fiscal
            .ObtenerFacturaPdfAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new DomainException("Complete los datos del emisor en Ajustes para descargar la factura."));

        // Act
        await viewModel.DescargarFacturaCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta(Arg.Any<string>(), "Complete los datos del emisor en Ajustes para descargar la factura.");
        _dialogo.DidNotReceive().ElegirRutaFacturaPdf(Arg.Any<string>());
    }

    [Fact]
    public async Task DescargarFactura_ElArchivoEstaBloqueado_AvisaSinCerrarLaPantalla()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5210, EstadoFiscalVentaEnum.Autorizada));
        _fiscal.ObtenerFacturaPdfAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(FacturaPdf());
        _dialogo.ElegirRutaFacturaPdf(Arg.Any<string>()).Returns(@"C:\Facturas\factura.pdf");
        _exportador
            .ExportarAsync(Arg.Any<FacturaPdfDto>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new IOException("El archivo está en uso."));

        // Act
        await viewModel.DescargarFacturaCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarAlerta("No se pudo guardar la factura", Arg.Is<string>(m => m.Contains("El archivo está en uso.")));
        viewModel.IsBusy.Should().BeFalse();
    }

    // ------------------------------------------------------------------ //
    // Reimprimir y Consola fiscal                                         //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task ReimprimirTicket_LlamaAlServicioConLaVentaDeLaFila()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));

        // Act
        await viewModel.ReimprimirTicketCommand.ExecuteAsync(fila);

        // Assert
        await _ventas.Received(1).ReimprimirTicketAsync(5240, Arg.Any<CancellationToken>());
        _dialogo.Received(1).MostrarAviso(Arg.Any<string>(), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task ReimprimirTicket_FallaLaImpresora_MuestraUnErrorSinRelanzar()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5240, EstadoFiscalVentaEnum.NoFacturada));
        _ventas
            .ReimprimirTicketAsync(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("sin papel"));

        // Act
        await viewModel.ReimprimirTicketCommand.ExecuteAsync(fila);

        // Assert
        _dialogo.Received(1).MostrarError("Error inesperado", Arg.Any<string>());
    }

    [Fact]
    public async Task VerEnConsola_FilaRechazadaDelGerente_NavegaALaConsolaFiscal()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5219, EstadoFiscalVentaEnum.Rechazada));

        // Act
        viewModel.VerEnConsolaCommand.Execute(fila);

        // Assert
        _navegacion.Received(1).NavigateTo<ConsolaFiscalView>();
    }

    [Fact]
    public async Task VerEnConsola_FilaAutorizada_NoNavega()
    {
        // Arrange
        var (viewModel, fila) = await CargadoConAsync(Venta(5210, EstadoFiscalVentaEnum.Autorizada));

        // Act
        viewModel.VerEnConsolaCommand.Execute(fila);

        // Assert
        _navegacion.DidNotReceive().NavigateTo<ConsolaFiscalView>();
    }
}
