using System.IO;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Fiscal;
using Retail.App.Views.Pages;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class ConsolaFiscalViewModelTests : IDisposable
{
    private const int IdGerente = 7;

    private readonly IFiscalService _fiscal = Substitute.For<IFiscalService>();
    private readonly IVentaService _ventas = Substitute.For<IVentaService>();
    private readonly ILiquidacionService _liquidaciones = Substitute.For<ILiquidacionService>();
    private readonly IConfiguracionComercialService _configuracion = Substitute.For<IConfiguracionComercialService>();
    private readonly ICurrentUserSession _sesion = Substitute.For<ICurrentUserSession>();
    private readonly ConsolaFiscalViewModel _sut;

    public ConsolaFiscalViewModelTests()
    {
        _sesion.EsGerente.Returns(true);
        _sesion.IdUsuario.Returns(IdGerente);
        _configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(DatosFiscales(cuit: "20123456786"));
        PrepararListado(Pendiente(1), Incierto(2), Rechazado(3));

        _sut = new ConsolaFiscalViewModel(_fiscal, _ventas, _liquidaciones, _configuracion, _sesion, NullLogger<ConsolaFiscalViewModel>.Instance);
    }

    [Fact]
    public async Task ReimprimirCommand_FacturaDeUnaLiquidacion_ReimprimeLaLiquidacionYNoUnaVenta()
    {
        // Arrange
        var fila = new ComprobanteFiscalFila(
            Comprobante(5, EstadoComprobanteFiscalEnum.Autorizado, 12, "Marcela Benítez") with { IdVenta = null, IdLiquidacion = 33 });

        // Act
        await _sut.ReimprimirCommand.ExecuteAsync(fila);

        // Assert
        fila.VentaTexto.Should().Be("Liq. 33");
        await _liquidaciones.Received(1).ReimprimirAsync(33, Arg.Any<CancellationToken>());
        await _ventas.DidNotReceiveWithAnyArgs().ReimprimirTicketAsync(default, default);
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    // ------------------------------------------------------------------ //
    // Datos de prueba                                                     //
    // ------------------------------------------------------------------ //

    private static DatosFiscalesComercioDto DatosFiscales(string? cuit)
    {
        return new DatosFiscalesComercioDto
        {
            CondicionFiscalEmisor = CondicionFiscalEmisorEnum.ResponsableInscripto,
            CuitEmisor = cuit,
            TopeConsumidorFinalAnonimo = 417288m
        };
    }

    private static ComprobanteFiscalDto Comprobante(int id, EstadoComprobanteFiscalEnum estado, int? numero, string? cliente, string? motivo = null)
    {
        return new ComprobanteFiscalDto
        {
            IdComprobante = id,
            IdVenta = 100 + id,
            TipoComprobante = TipoComprobanteFiscalEnum.FacturaB,
            PuntoVenta = 3,
            NumeroComprobante = numero,
            Estado = estado,
            ImporteTotal = 12500m,
            MotivoUltimoError = motivo,
            CantidadIntentos = 2,
            FechaVenta = new DateTime(2026, 11, 20, 15, 30, 0, DateTimeKind.Utc),
            ClienteNombre = cliente
        };
    }

    private static ComprobanteFiscalDto Pendiente(int id) => Comprobante(id, EstadoComprobanteFiscalEnum.PendienteDeEmision, null, null, "Sin conexión con ARCA");

    private static ComprobanteFiscalDto Incierto(int id) => Comprobante(id, EstadoComprobanteFiscalEnum.Incierto, 41, "Marcela Benítez", "Tiempo de espera agotado");

    private static ComprobanteFiscalDto Rechazado(int id) => Comprobante(id, EstadoComprobanteFiscalEnum.Rechazado, null, "Papelera San Martín S.R.L.", "Documento del receptor inválido");

    private void PrepararListado(params ComprobanteFiscalDto[] items)
    {
        _fiscal.ListarNoAutorizadosAsync(Arg.Any<ConsultaComprobantesFiscalesDto>(), Arg.Any<CancellationToken>())
            .Returns(new ComprobantesFiscalesPaginadosDto
            {
                Items = items,
                TotalRegistros = items.Length,
                PaginaActual = 1,
                TamanoPagina = 15
            });
    }

    private int LlamadasAlListado => _fiscal.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IFiscalService.ListarNoAutorizadosAsync));

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        var limite = DateTime.UtcNow.AddSeconds(5);
        while (!condicion() && DateTime.UtcNow < limite)
        {
            await Task.Delay(10);
        }

        condicion().Should().BeTrue("la condición debía cumplirse antes de 5 segundos");
    }

    private async Task<Task> IniciarReintentoDeTodosAsync()
    {
        await _sut.InicializarAsync();
        _sut.SeleccionarTodos = true;
        return _sut.ReintentarLoteCommand.ExecuteAsync(null);
    }

    // ------------------------------------------------------------------ //
    // Carga                                                               //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task InicializarAsync_Gerente_CargaLaPrimeraPaginaSinFiltro()
    {
        await _sut.InicializarAsync();

        _sut.Comprobantes.Select(c => c.IdComprobante).Should().Equal(1, 2, 3);
        _sut.FacturacionInactiva.Should().BeFalse();
        _sut.EstaVacio.Should().BeFalse();
        await _fiscal.Received(1).ListarNoAutorizadosAsync(
            Arg.Is<ConsultaComprobantesFiscalesDto>(c => c.Estados.Count == 0 && c.Pagina == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InicializarAsync_UsuarioNoGerente_NoConsultaNadaYAvisa()
    {
        _sesion.EsGerente.Returns(false);

        await _sut.InicializarAsync();

        _sut.Comprobantes.Should().BeEmpty();
        _sut.MensajeError.Should().Contain("solo para el Gerente");
        await _fiscal.DidNotReceiveWithAnyArgs().ListarNoAutorizadosAsync(default!, default);
        _sut.ReintentarLoteCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task InicializarAsync_SinCuitCargado_MarcaLaFacturacionComoInactiva()
    {
        _configuracion.ObtenerDatosFiscalesAsync(Arg.Any<CancellationToken>()).Returns(DatosFiscales(cuit: null));

        await _sut.InicializarAsync();

        _sut.FacturacionInactiva.Should().BeTrue();
        _sut.Comprobantes.Should().HaveCount(3, "lo que quedó de antes sigue disponible");
    }

    [Fact]
    public async Task InicializarAsync_SinComprobantes_MuestraElEstadoVacioAmable()
    {
        PrepararListado();

        await _sut.InicializarAsync();

        _sut.EstaVacio.Should().BeTrue();
        _sut.TextoVacio.Should().Be("No hay comprobantes pendientes");
    }

    [Fact]
    public async Task InicializarAsync_ElServicioFalla_MuestraElErrorYNoElEstadoVacio()
    {
        _fiscal.ListarNoAutorizadosAsync(Arg.Any<ConsultaComprobantesFiscalesDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("sin base"));

        await _sut.InicializarAsync();

        _sut.TieneMensajeError.Should().BeTrue();
        _sut.EstaVacio.Should().BeFalse();
    }

    [Fact]
    public async Task FiltroEstado_AplicarUnEstado_ConsultaSoloEseEstadoDesdeLaPrimeraPagina()
    {
        await _sut.InicializarAsync();
        var llamadasPrevias = LlamadasAlListado;

        foreach (var opcion in _sut.FiltroEstado.Grupos.SelectMany(g => g.Opciones))
        {
            opcion.Seleccionada = opcion.Id == (int)EstadoComprobanteFiscalEnum.Incierto;
        }

        _sut.FiltroEstado.AplicarCommand.Execute(null);

        await EsperarAsync(() => LlamadasAlListado == llamadasPrevias + 1);
        await _fiscal.Received(1).ListarNoAutorizadosAsync(
            Arg.Is<ConsultaComprobantesFiscalesDto>(c => c.Estados.Count == 1 && c.Estados[0] == EstadoComprobanteFiscalEnum.Incierto && c.Pagina == 1),
            Arg.Any<CancellationToken>());
        _sut.HayFiltrosActivos.Should().BeTrue();
    }

    [Fact]
    public async Task LimpiarFiltros_ConUnEstadoAplicado_ConsultaTodosOtraVez()
    {
        await _sut.InicializarAsync();
        foreach (var opcion in _sut.FiltroEstado.Grupos.SelectMany(g => g.Opciones))
        {
            opcion.Seleccionada = opcion.Id == (int)EstadoComprobanteFiscalEnum.Rechazado;
        }

        _sut.FiltroEstado.AplicarCommand.Execute(null);
        await EsperarAsync(() => LlamadasAlListado == 2);

        _sut.LimpiarFiltrosCommand.Execute(null);

        await EsperarAsync(() => LlamadasAlListado == 3);
        _sut.HayFiltrosActivos.Should().BeFalse();
        var ultimaConsulta = (ConsultaComprobantesFiscalesDto)_fiscal.ReceivedCalls()
            .Last(c => c.GetMethodInfo().Name == nameof(IFiscalService.ListarNoAutorizadosAsync))
            .GetArguments()[0]!;
        ultimaConsulta.Estados.Should().BeEmpty();
    }

    // ------------------------------------------------------------------ //
    // Filas                                                               //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task Filas_SegunElComprobante_MuestranNumeroTipoYClienteLegibles()
    {
        await _sut.InicializarAsync();

        var pendiente = _sut.Comprobantes[0];
        var incierto = _sut.Comprobantes[1];

        pendiente.NumeroTexto.Should().Be("Sin número");
        pendiente.ClienteTexto.Should().Be("Consumidor Final");
        pendiente.EstadoTexto.Should().Be("Pendiente de emisión");
        incierto.NumeroTexto.Should().Be("00003-00000041");
        incierto.TipoTexto.Should().Be("Factura B");
        incierto.ClienteTexto.Should().Be("Marcela Benítez");
        incierto.PuedeReimprimir.Should().BeFalse();
    }

    // ------------------------------------------------------------------ //
    // Selección                                                           //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task SeleccionarTodos_Marcado_SeleccionaLasFilasYHabilitaElLote()
    {
        await _sut.InicializarAsync();
        _sut.ReintentarLoteCommand.CanExecute(null).Should().BeFalse("sin selección no hay nada que reintentar");

        _sut.SeleccionarTodos = true;

        _sut.CantidadSeleccionados.Should().Be(3);
        _sut.Comprobantes.Should().OnlyContain(c => c.EstaSeleccionado);
        _sut.ReintentarLoteCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task EstaSeleccionado_UnaSolaFila_DejaLaCasillaDelEncabezadoEnEstadoIntermedio()
    {
        await _sut.InicializarAsync();

        _sut.Comprobantes[1].EstaSeleccionado = true;

        _sut.CantidadSeleccionados.Should().Be(1);
        _sut.SeleccionarTodos.Should().BeNull();
    }

    // ------------------------------------------------------------------ //
    // Reintento en lote                                                   //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task ReintentarLote_ConFilasMarcadas_PideAlServicioSoloEsosIdsComoGerente()
    {
        await _sut.InicializarAsync();
        _sut.Comprobantes[0].EstaSeleccionado = true;
        _sut.Comprobantes[2].EstaSeleccionado = true;
        _fiscal.ReintentarLoteAsync(default, default!, default, default).ReturnsForAnyArgs(Resultado(autorizados: [Comprobante(1, EstadoComprobanteFiscalEnum.Autorizado, 50, null)], rechazados: 1));

        await _sut.ReintentarLoteCommand.ExecuteAsync(null);

        await _fiscal.Received(1).ReintentarLoteAsync(
            IdGerente,
            Arg.Is<IReadOnlyList<int>>(ids => ids.Count == 2 && ids[0] == 1 && ids[1] == 3),
            Arg.Any<IProgress<int>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReintentarLote_Terminado_ActualizaLasFilasYMuestraElResumen()
    {
        _fiscal.ReintentarLoteAsync(default, default!, default, default).ReturnsForAnyArgs(new ReintentoLoteResultadoDto
        {
            TotalProcesados = 3,
            TotalAutorizados = 1,
            TotalRechazados = 1,
            TotalSinResolver = 1,
            ComprobantesActualizados =
            [
                // El lote no trae la fecha de la venta ni el cliente: la fila conserva los suyos
                Comprobante(2, EstadoComprobanteFiscalEnum.Autorizado, 41, cliente: null) with { FechaVenta = null, Cae = "70123456789012" },
                Comprobante(3, EstadoComprobanteFiscalEnum.Rechazado, null, "Papelera San Martín S.R.L.", "Rechazado por ARCA"),
                Comprobante(1, EstadoComprobanteFiscalEnum.PendienteDeEmision, null, null, "Sin conexión con ARCA")
            ]
        });

        var tarea = await IniciarReintentoDeTodosAsync();
        await tarea;

        var autorizado = _sut.Comprobantes.Single(c => c.IdComprobante == 2);
        autorizado.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        autorizado.PuedeReimprimir.Should().BeTrue("un autorizado sigue a la vista para reimprimir su factura");
        autorizado.PuedeSeleccionarse.Should().BeFalse();
        autorizado.ClienteTexto.Should().Be("Marcela Benítez");
        autorizado.FechaTexto.Should().NotBeEmpty();
        _sut.Comprobantes.Should().HaveCount(3, "el lote actualiza en el lugar; la lista se recarga con Actualizar");
        _sut.CantidadSeleccionados.Should().Be(0);
        _sut.TextoAviso.Should().Be("3 comprobantes procesados: 1 autorizado, 1 rechazado, 1 quedó sin resolver por una falla de comunicación con ARCA.");
        _sut.AvisoEsAdvertencia.Should().BeTrue();
        _sut.EstaReintentando.Should().BeFalse();
    }

    [Fact]
    public async Task ReintentarLote_TodosAutorizados_AvisaComoExito()
    {
        _fiscal.ReintentarLoteAsync(default, default!, default, default).ReturnsForAnyArgs(Resultado(
            autorizados:
            [
                Comprobante(1, EstadoComprobanteFiscalEnum.Autorizado, 10, null),
                Comprobante(2, EstadoComprobanteFiscalEnum.Autorizado, 11, null)
            ],
            rechazados: 0));

        var tarea = await IniciarReintentoDeTodosAsync();
        await tarea;

        _sut.TextoAviso.Should().Be("2 comprobantes procesados: 2 autorizados.");
        _sut.AvisoEsExito.Should().BeTrue();
    }

    [Fact]
    public async Task ReintentarLote_ElServicioInformaProgreso_ActualizaElAvanceMientrasCorre()
    {
        var liberar = new TaskCompletionSource();
        _fiscal.ReintentarLoteAsync(default, default!, default, default).ReturnsForAnyArgs(async ci =>
        {
            var progreso = ci.ArgAt<IProgress<int>?>(2);
            progreso?.Report(1);
            progreso?.Report(2);
            await liberar.Task;
            return Resultado(autorizados: [], rechazados: 0);
        });

        var tarea = await IniciarReintentoDeTodosAsync();

        await EsperarAsync(() => _sut.ProgresoActual == 2);
        _sut.EstaReintentando.Should().BeTrue();
        _sut.ProgresoTotal.Should().Be(3);
        _sut.TextoProgreso.Should().Contain("2 de 3");
        _sut.ReintentarLoteCommand.CanExecute(null).Should().BeFalse("no se lanzan dos lotes a la vez");
        _sut.CancelarLoteCommand.CanExecute(null).Should().BeTrue();

        liberar.SetResult();
        await tarea;
        _sut.EstaReintentando.Should().BeFalse();
        _sut.CancelarLoteCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task CancelarLote_MientrasCorre_CortaElLoteRecargaYAvisa()
    {
        var arranco = new TaskCompletionSource();
        _fiscal.ReintentarLoteAsync(default, default!, default, default).ReturnsForAnyArgs(async ci =>
        {
            var token = ci.ArgAt<CancellationToken>(3);
            arranco.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return Resultado(autorizados: [], rechazados: 0);
        });

        var tarea = await IniciarReintentoDeTodosAsync();
        await arranco.Task;
        var consultasAntes = LlamadasAlListado;

        _sut.CancelarLoteCommand.Execute(null);
        await tarea;

        _sut.EstaReintentando.Should().BeFalse();
        _sut.AvisoEsAdvertencia.Should().BeTrue();
        _sut.TextoAviso.Should().Contain("Se canceló el reintento");
        LlamadasAlListado.Should().Be(consultasAntes + 1, "al cancelar se vuelve a consultar lo que quedó guardado");
    }

    [Fact]
    public async Task ReintentarLote_ElServicioRechazaPorReglaDeNegocio_MuestraElMensajeComoError()
    {
        _fiscal.ReintentarLoteAsync(default, default!, default, default)
            .ThrowsAsyncForAnyArgs(new DomainException("Solo el Gerente puede reintentar comprobantes."));

        var tarea = await IniciarReintentoDeTodosAsync();
        await tarea;

        _sut.AvisoEsError.Should().BeTrue();
        _sut.TextoAviso.Should().Be("Solo el Gerente puede reintentar comprobantes.");
        _sut.EstaReintentando.Should().BeFalse();
    }

    [Fact]
    public async Task ReintentarLote_ErrorInesperado_NoFiltraElDetalleTecnico()
    {
        _fiscal.ReintentarLoteAsync(default, default!, default, default)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("detalle interno de SQL"));

        var tarea = await IniciarReintentoDeTodosAsync();
        await tarea;

        _sut.AvisoEsError.Should().BeTrue();
        _sut.TextoAviso.Should().NotContain("SQL");
        _sut.TextoAviso.Should().Contain("log");
    }

    private static ReintentoLoteResultadoDto Resultado(IReadOnlyList<ComprobanteFiscalDto> autorizados, int rechazados)
    {
        return new ReintentoLoteResultadoDto
        {
            TotalProcesados = autorizados.Count + rechazados,
            TotalAutorizados = autorizados.Count,
            TotalRechazados = rechazados,
            TotalSinResolver = 0,
            ComprobantesActualizados = autorizados
        };
    }

    // ------------------------------------------------------------------ //
    // Reimpresión                                                         //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task Reimprimir_FilaAutorizada_LlamaAlServicioConLaVentaYAvisa()
    {
        PrepararListado(Comprobante(5, EstadoComprobanteFiscalEnum.Autorizado, 77, "Marcela Benítez"));
        await _sut.InicializarAsync();

        await _sut.ReimprimirCommand.ExecuteAsync(_sut.Comprobantes[0]);

        await _ventas.Received(1).ReimprimirTicketAsync(105, Arg.Any<CancellationToken>());
        _sut.AvisoEsExito.Should().BeTrue();
        _sut.TextoAviso.Should().Contain("00003-00000077");
    }

    [Fact]
    public async Task VerVenta_FilaDeLaGrilla_NavegaALaPantallaVentasBuscandoEsaVenta()
    {
        // Arrange
        var navegacion = Substitute.For<INavigationService>();
        Action<VentasView>? configurar = null;
        navegacion
            .When(n => n.NavigateTo(Arg.Any<Action<VentasView>>()))
            .Do(llamada => configurar = llamada.Arg<Action<VentasView>>());
        using var consola = new ConsolaFiscalViewModel(_fiscal, _ventas, _liquidaciones, _configuracion, _sesion, NullLogger<ConsolaFiscalViewModel>.Instance, navegacion);
        PrepararListado(Comprobante(5, EstadoComprobanteFiscalEnum.Rechazado, null, "Marcela Benítez"));
        await consola.InicializarAsync();

        // Act
        consola.VerVentaCommand.Execute(consola.Comprobantes[0]);

        // Assert
        configurar.Should().NotBeNull("la pantalla Ventas se abre preconfigurada");
        var ventas = EnlacesAVentas.Aplicar(configurar!);
        ventas.TextoBusqueda.Should().Be("105");
        ventas.ArmarConsulta().NumeroVenta.Should().Be(105);
    }

    [Fact]
    public async Task Reimprimir_FilaNoAutorizada_NoImprimeNada()
    {
        await _sut.InicializarAsync();

        await _sut.ReimprimirCommand.ExecuteAsync(_sut.Comprobantes[0]);

        await _ventas.DidNotReceiveWithAnyArgs().ReimprimirTicketAsync(default, default);
        _sut.TieneAviso.Should().BeFalse();
    }

    [Fact]
    public async Task Reimprimir_LaImpresoraFalla_AvisaComoError()
    {
        PrepararListado(Comprobante(5, EstadoComprobanteFiscalEnum.Autorizado, 77, null));
        _ventas.ReimprimirTicketAsync(default, default).ThrowsAsyncForAnyArgs(new IOException("sin papel"));
        await _sut.InicializarAsync();

        await _sut.ReimprimirCommand.ExecuteAsync(_sut.Comprobantes[0]);

        _sut.AvisoEsError.Should().BeTrue();
        _sut.IsBusy.Should().BeFalse();
    }

    [Fact]
    public async Task CerrarAviso_ConUnAvisoVisible_LoOculta()
    {
        PrepararListado(Comprobante(5, EstadoComprobanteFiscalEnum.Autorizado, 77, null));
        await _sut.InicializarAsync();
        await _sut.ReimprimirCommand.ExecuteAsync(_sut.Comprobantes[0]);

        _sut.CerrarAvisoCommand.Execute(null);

        _sut.TieneAviso.Should().BeFalse();
    }

    [Fact]
    public void OpcionesDelFiltro_Estado_SonLosTresNoAutorizados()
    {
        _sut.FiltroEstado.Grupos.SelectMany(g => g.Opciones).Select(o => o.Nombre)
            .Should().Equal("Pendiente de emisión", "Incierto", "Rechazado");
    }
}
