using System.IO;
using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.App.Services;
using Retail.App.UnitTests.Helpers;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Pedidos;
using Retail.Application.DTOs.Pedidos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.App.UnitTests.ViewModels;

public class PedidosViewModelTests : IDisposable
{
    private const int IdPedido = 12;
    private const int IdCatalogo = 40;

    private readonly IPedidoService _pedidoService = Substitute.For<IPedidoService>();
    private readonly IProveedorService _proveedorService = Substitute.For<IProveedorService>();
    private readonly IPedidoDialogService _dialogService = Substitute.For<IPedidoDialogService>();
    private readonly PedidosViewModel _sut;

    public PedidosViewModelTests()
    {
        _proveedorService.ListarProveedoresAsync(Arg.Any<CancellationToken>()).Returns(new List<ProveedorDto>
        {
            new() { IdProveedor = 2, RazonSocial = "Zeta Papelera", Cuit = "30-22222222-2" },
            new() { IdProveedor = 1, RazonSocial = "Alfa Distribuidora", Cuit = "30-11111111-1" }
        });
        PrepararListado(EstadoPedidoEnum.Borrador);
        PrepararDetalle(EstadoPedidoEnum.Borrador);

        _sut = new PedidosViewModel(
            _pedidoService,
            _proveedorService,
            _dialogService,
            new RelojDePrueba(new DateTimeOffset(2026, 10, 28, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<PedidosViewModel>.Instance);
    }

    public void Dispose()
    {
        _sut.Dispose();
        GC.SuppressFinalize(this);
    }

    private void PrepararListado(EstadoPedidoEnum estado)
    {
        _pedidoService.ListarPedidosAsync(Arg.Any<ConsultaPedidosDto>(), Arg.Any<CancellationToken>()).Returns(new PedidosPaginadosDto
        {
            Items = new[]
            {
                new PedidoResumenDto
                {
                    IdPedido = IdPedido,
                    IdProveedor = 1,
                    RazonSocialProveedor = "Alfa Distribuidora",
                    Estado = estado,
                    FechaCreacion = new DateTime(2026, 10, 27, 15, 0, 0),
                    CantidadRenglones = 1,
                    TotalEstimado = 3000m
                }
            },
            TotalRegistros = 1,
            PaginaActual = 1,
            TamanoPagina = 20
        });
    }

    private void PrepararDetalle(EstadoPedidoEnum estado, int renglones = 1)
    {
        _pedidoService.ObtenerDetalleAsync(IdPedido, Arg.Any<CancellationToken>()).Returns(new PedidoDetalleDto
        {
            IdPedido = IdPedido,
            IdProveedor = 1,
            RazonSocialProveedor = "Alfa Distribuidora",
            Estado = estado,
            FechaCreacion = new DateTime(2026, 10, 27, 15, 0, 0),
            CantidadRenglones = renglones,
            TotalEstimado = 3000m,
            MotivoCancelacion = estado == EstadoPedidoEnum.Cancelado ? "Sin stock en el proveedor" : null,
            Renglones = Enumerable.Range(0, renglones).Select(i => new RenglonPedidoDto
            {
                IdCatalogoProveedor = IdCatalogo + i,
                IdArticulo = 100 + i,
                CodigoProveedor = $"COD-{i}",
                Descripcion = $"Cuaderno {i}",
                Cantidad = 2,
                CostoPactado = 1500m,
                Subtotal = 3000m
            }).ToList()
        });
    }

    /// <summary>Inicializa la pantalla y selecciona el único pedido, esperando a que se muestre su detalle.</summary>
    private async Task InicializarYSeleccionarAsync()
    {
        await _sut.InicializarAsync();
        _sut.PedidoSeleccionado = _sut.Pedidos.Single();
        await EsperarAsync(() => _sut.Detalle is not null);
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        for (int i = 0; i < 100 && !condicion(); i++)
        {
            await Task.Delay(20);
        }

        condicion().Should().BeTrue("la condición debía cumplirse tras la carga asíncrona");
    }

    private int LlamadasAlListado => _pedidoService.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IPedidoService.ListarPedidosAsync));

    /// <summary>Marca las opciones indicadas del filtro y lo aplica, como hace el usuario con las casillas y "Aplicar".</summary>
    private static void AplicarFiltro(FiltroColumnaViewModel filtro, params int[] ids)
    {
        foreach (var opcion in filtro.Grupos.SelectMany(g => g.Opciones))
        {
            opcion.Seleccionada = ids.Contains(opcion.Id);
        }

        filtro.AplicarCommand.Execute(null);
    }

    [Fact]
    public async Task InicializarAsync_CargaOpcionesDeProveedorOrdenadasYPrimeraPaginaSinFiltros()
    {
        await _sut.InicializarAsync();

        _sut.FiltroProveedor.Grupos.SelectMany(g => g.Opciones).Select(o => o.Nombre)
            .Should().Equal("Alfa Distribuidora", "Zeta Papelera");
        _sut.FiltroEstado.Grupos.SelectMany(g => g.Opciones).Select(o => o.Id)
            .Should().Equal((int)EstadoPedidoEnum.Borrador, (int)EstadoPedidoEnum.Emitido, (int)EstadoPedidoEnum.Recibido, (int)EstadoPedidoEnum.Cancelado);
        _sut.Pedidos.Should().ContainSingle().Which.IdPedido.Should().Be(IdPedido);
        await _pedidoService.Received(1).ListarPedidosAsync(
            Arg.Is<ConsultaPedidosDto>(c => c.Estados.Count == 0 && c.IdsProveedor.Count == 0 && c.Pagina == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltroEstado_AplicaVariosEstados_ConsultaPorEstadosDesdeLaPrimeraPagina()
    {
        await _sut.InicializarAsync();
        _sut.PaginaActual = 3;

        AplicarFiltro(_sut.FiltroEstado, (int)EstadoPedidoEnum.Borrador, (int)EstadoPedidoEnum.Emitido);

        await EsperarAsync(() => LlamadasAlListado == 2);
        _sut.PaginaActual.Should().Be(1);
        await _pedidoService.Received(1).ListarPedidosAsync(
            Arg.Is<ConsultaPedidosDto>(c => c.Estados.SequenceEqual(new[] { EstadoPedidoEnum.Borrador, EstadoPedidoEnum.Emitido }) && c.Pagina == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FiltroFecha_AplicaUnRango_ConsultaConLosExtremosEnUtcDesdeLaPrimeraPagina()
    {
        await _sut.InicializarAsync();
        _sut.PaginaActual = 3;

        _sut.FiltroFecha.BorradorDesde = new DateTime(2026, 10, 26);
        _sut.FiltroFecha.BorradorHasta = new DateTime(2026, 10, 28);
        _sut.FiltroFecha.AplicarCommand.Execute(null);

        await EsperarAsync(() => LlamadasAlListado == 2);
        _sut.PaginaActual.Should().Be(1);
        await _pedidoService.Received(1).ListarPedidosAsync(
            Arg.Is<ConsultaPedidosDto>(c =>
                c.FechaDesdeUtc == new DateTime(2026, 10, 26, 3, 0, 0) &&
                c.FechaHastaUtc == new DateTime(2026, 10, 29, 3, 0, 0) &&
                c.Pagina == 1),
            Arg.Any<CancellationToken>());
        _sut.HayFiltrosActivos.Should().BeTrue();
    }

    [Fact]
    public async Task FiltroProveedor_AplicaUnProveedor_ConsultaPorEseProveedor()
    {
        await _sut.InicializarAsync();

        AplicarFiltro(_sut.FiltroProveedor, 2);

        await EsperarAsync(() => LlamadasAlListado == 2);
        await _pedidoService.Received(1).ListarPedidosAsync(
            Arg.Is<ConsultaPedidosDto>(c => c.IdsProveedor.Count == 1 && c.IdsProveedor[0] == 2),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TextoBusqueda_Cambia_ConsultaConElTermino()
    {
        await _sut.InicializarAsync();

        _sut.TextoBusqueda = "alfa";

        await EsperarAsync(() => LlamadasAlListado == 2);
        await _pedidoService.Received(1).ListarPedidosAsync(
            Arg.Is<ConsultaPedidosDto>(c => c.TerminoBusqueda == "alfa" && c.Pagina == 1),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HayFiltrosActivos_ConFiltroDeColumna_HabilitaLimpiarFiltros()
    {
        await _sut.InicializarAsync();
        _sut.LimpiarFiltrosCommand.CanExecute(null).Should().BeFalse();

        AplicarFiltro(_sut.FiltroEstado, (int)EstadoPedidoEnum.Cancelado);

        _sut.HayFiltrosActivos.Should().BeTrue();
        _sut.LimpiarFiltrosCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task LimpiarFiltros_ConBusquedaYFiltros_QuitaTodoYConsultaUnaSolaVez()
    {
        await _sut.InicializarAsync();
        AplicarFiltro(_sut.FiltroProveedor, 1);
        await EsperarAsync(() => LlamadasAlListado == 2);
        _sut.TextoBusqueda = "alfa";
        await EsperarAsync(() => LlamadasAlListado == 3);

        _sut.LimpiarFiltrosCommand.Execute(null);

        await EsperarAsync(() => LlamadasAlListado == 4);
        _sut.TextoBusqueda.Should().BeEmpty();
        _sut.FiltroProveedor.HayFiltroActivo.Should().BeFalse();
        _sut.HayFiltrosActivos.Should().BeFalse();
        LlamadasAlListado.Should().Be(4, "limpiar todo consulta una sola vez");
        // Sin filtros: la carga inicial y la de limpiar
        await _pedidoService.Received(2).ListarPedidosAsync(
            Arg.Is<ConsultaPedidosDto>(c => string.IsNullOrEmpty(c.TerminoBusqueda) && c.Estados.Count == 0 && c.IdsProveedor.Count == 0),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PedidoSeleccionado_Borrador_MuestraDetalleConRenglonesEditablesYPermiteEmitir()
    {
        await InicializarYSeleccionarAsync();

        _sut.EsBorrador.Should().BeTrue();
        _sut.Renglones.Should().ContainSingle().Which.EsEditable.Should().BeTrue();
        _sut.EmitirCommand.CanExecute(null).Should().BeTrue();
        _sut.PuedeCancelarse.Should().BeTrue();
    }

    [Theory]
    [InlineData(EstadoPedidoEnum.Emitido, false, true)]
    [InlineData(EstadoPedidoEnum.Recibido, false, false)]
    [InlineData(EstadoPedidoEnum.Cancelado, false, false)]
    public async Task PedidoSeleccionado_SegunEstado_HabilitaSoloLasAccionesPermitidas(
        EstadoPedidoEnum estado, bool puedeEmitir, bool puedeCancelarse)
    {
        PrepararListado(estado);
        PrepararDetalle(estado);

        await InicializarYSeleccionarAsync();

        _sut.EmitirCommand.CanExecute(null).Should().Be(puedeEmitir);
        _sut.PuedeCancelarse.Should().Be(puedeCancelarse);
        _sut.Renglones.Should().OnlyContain(r => !r.EsEditable, "solo un borrador permite editar renglones");
    }

    [Fact]
    public async Task PedidoSeleccionado_BorradorSinRenglones_NoPermiteEmitir()
    {
        PrepararDetalle(EstadoPedidoEnum.Borrador, renglones: 0);

        await InicializarYSeleccionarAsync();

        _sut.EmitirCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task EmitirCommand_UsuarioNoConfirma_NoLlamaAlServicio()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        await _sut.EmitirCommand.ExecuteAsync(null);

        await _pedidoService.DidNotReceive().EmitirAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmitirCommand_Confirmado_EmiteYRecarga()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _pedidoService.ClearReceivedCalls();

        await _sut.EmitirCommand.ExecuteAsync(null);

        await _pedidoService.Received(1).EmitirAsync(IdPedido, Arg.Any<CancellationToken>());
        await _pedidoService.Received(1).ListarPedidosAsync(Arg.Any<ConsultaPedidosDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelarCommand_SinMotivo_EstaDeshabilitado()
    {
        await InicializarYSeleccionarAsync();

        _sut.MotivoParaCancelar = "   ";

        _sut.CancelarCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task CancelarCommand_ConMotivoYConfirmado_CancelaConElMotivoSinEspacios()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _sut.MotivoParaCancelar = "  El proveedor no tiene stock  ";

        await _sut.CancelarCommand.ExecuteAsync(null);

        await _pedidoService.Received(1).CancelarAsync(
            Arg.Is<CancelarPedidoDto>(d => d.IdPedido == IdPedido && d.Motivo == "El proveedor no tiene stock"),
            Arg.Any<CancellationToken>());
        _dialogService.Received(1).Confirmar("Cancelar pedido", Arg.Is<string>(m => m.Contains("El proveedor no tiene stock")));
    }

    [Fact]
    public async Task EmitirCommand_TransicionInvalida_MuestraAlertaYRecarga()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _pedidoService.EmitirAsync(IdPedido, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TransicionPedidoInvalidaException(EstadoPedidoEnum.Cancelado, "emitir"));
        _pedidoService.ClearReceivedCalls();

        await _sut.EmitirCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("El pedido cambió de estado", Arg.Any<string>());
        await _pedidoService.Received(1).ListarPedidosAsync(Arg.Any<ConsultaPedidosDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmitirCommand_ConflictoDeConcurrencia_MuestraAlertaYRecarga()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _pedidoService.EmitirAsync(IdPedido, Arg.Any<CancellationToken>()).ThrowsAsync(new ConflictoDeConcurrenciaException());
        _pedidoService.ClearReceivedCalls();

        await _sut.EmitirCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("Pedido modificado en otra terminal", Arg.Any<string>());
        await _pedidoService.Received(1).ListarPedidosAsync(Arg.Any<ConsultaPedidosDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelarCommand_ValidacionRechazada_MuestraElMensajeEnLinea()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _sut.MotivoParaCancelar = "x";
        _pedidoService.CancelarAsync(Arg.Any<CancelarPedidoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException(new[] { new ValidationFailure("Motivo", "El motivo es demasiado corto.") }));

        await _sut.CancelarCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Be("El motivo es demasiado corto.");
        _dialogService.DidNotReceive().MostrarAlerta(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task EmitirCommand_ErrorInesperado_MuestraErrorGenericoSinDetallesTecnicos()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _pedidoService.EmitirAsync(IdPedido, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("detalle interno"));

        await _sut.EmitirCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarError("Error inesperado", Arg.Is<string>(m => !m.Contains("detalle interno")));
    }

    // ------------------------------------------------------------------ //
    // Guardar cambios de cantidad (G3): todos los renglones juntos         //
    // ------------------------------------------------------------------ //

    private async Task SeleccionarConRenglonesAsync(int renglones)
    {
        PrepararDetalle(EstadoPedidoEnum.Borrador, renglones);
        await InicializarYSeleccionarAsync();
    }

    [Fact]
    public async Task GuardarCambiosCommand_SinCantidadesEditadas_EstaDeshabilitado()
    {
        await SeleccionarConRenglonesAsync(2);

        _sut.HayCambiosSinGuardar.Should().BeFalse();
        _sut.GuardarCambiosCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCambiosCommand_AlEditarUnaCantidad_SeHabilitaYAvisaElCambio()
    {
        await SeleccionarConRenglonesAsync(2);
        var avisos = new List<string?>();
        _sut.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        _sut.Renglones[0].Cantidad = 7;

        _sut.HayCambiosSinGuardar.Should().BeTrue();
        _sut.GuardarCambiosCommand.CanExecute(null).Should().BeTrue();
        avisos.Should().Contain(nameof(PedidosViewModel.HayCambiosSinGuardar));
    }

    [Fact]
    public async Task GuardarCambiosCommand_VariosRenglonesEditados_LosGuardaJuntosEnUnaSolaLlamada()
    {
        await SeleccionarConRenglonesAsync(3);
        _sut.Renglones[0].Cantidad = 7;
        _sut.Renglones[2].Cantidad = 11;

        await _sut.GuardarCambiosCommand.ExecuteAsync(null);

        await _pedidoService.Received(1).CambiarCantidadesAsync(
            Arg.Is<CambiarCantidadesPedidoDto>(d =>
                d.IdPedido == IdPedido
                && d.Renglones.Count == 2
                && d.Renglones.Any(r => r.IdCatalogoProveedor == IdCatalogo && r.Cantidad == 7)
                && d.Renglones.Any(r => r.IdCatalogoProveedor == IdCatalogo + 2 && r.Cantidad == 11)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GuardarCambiosCommand_TrasGuardar_RecargaYLaPantallaQuedaSinCambiosPendientes()
    {
        await SeleccionarConRenglonesAsync(1);
        _sut.Renglones[0].Cantidad = 7;
        PrepararDetalle(EstadoPedidoEnum.Borrador);
        _pedidoService.ClearReceivedCalls();

        await _sut.GuardarCambiosCommand.ExecuteAsync(null);

        await _pedidoService.Received(1).ListarPedidosAsync(Arg.Any<ConsultaPedidosDto>(), Arg.Any<CancellationToken>());
        await EsperarAsync(() => !_sut.HayCambiosSinGuardar && _sut.Renglones.Count == 1);
    }

    [Fact]
    public async Task GuardarCambiosCommand_CantidadMenorAUno_NoCuentaComoCambio()
    {
        await SeleccionarConRenglonesAsync(1);

        _sut.Renglones[0].Cantidad = 0;

        _sut.Renglones[0].TieneCambios.Should().BeFalse();
        _sut.GuardarCambiosCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task GuardarCambiosCommand_ValidacionRechazada_MuestraElMensajeEnLineaSinRecargar()
    {
        await SeleccionarConRenglonesAsync(1);
        _sut.Renglones[0].Cantidad = 7;
        _pedidoService.CambiarCantidadesAsync(Arg.Any<CambiarCantidadesPedidoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ValidationException(new[] { new ValidationFailure("Renglones", "La cantidad pedida debe ser al menos 1.") }));
        _pedidoService.ClearReceivedCalls();

        await _sut.GuardarCambiosCommand.ExecuteAsync(null);

        _sut.MensajeError.Should().Be("La cantidad pedida debe ser al menos 1.");
        await _pedidoService.DidNotReceive().ListarPedidosAsync(Arg.Any<ConsultaPedidosDto>(), Arg.Any<CancellationToken>());
        _sut.Renglones[0].Cantidad.Should().Be(7, "lo escrito no se pierde si el guardado se rechaza");
    }

    // ------------------------------------------------------------------ //
    // Emitir guarda primero lo que hay en pantalla                          //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task EmitirCommand_ConCantidadesSinGuardar_LasGuardaPrimeroYDespuesEmite()
    {
        await SeleccionarConRenglonesAsync(1);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _sut.Renglones[0].Cantidad = 7;

        await _sut.EmitirCommand.ExecuteAsync(null);

        _dialogService.Received(1).Confirmar("Emitir pedido", Arg.Is<string>(m => m.Contains("Se guardarán 1 cambio(s)")));
        Received.InOrder(() =>
        {
            _pedidoService.CambiarCantidadesAsync(
                Arg.Is<CambiarCantidadesPedidoDto>(d => d.Renglones.Single().Cantidad == 7),
                Arg.Any<CancellationToken>());
            _pedidoService.EmitirAsync(IdPedido, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task EmitirCommand_SinCantidadesSinGuardar_NoGuardaNadaYElMensajeNoMencionaGuardado()
    {
        await SeleccionarConRenglonesAsync(1);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await _sut.EmitirCommand.ExecuteAsync(null);

        _dialogService.Received(1).Confirmar("Emitir pedido", Arg.Is<string>(m => !m.Contains("Se guardarán")));
        await _pedidoService.DidNotReceive().CambiarCantidadesAsync(Arg.Any<CambiarCantidadesPedidoDto>(), Arg.Any<CancellationToken>());
        await _pedidoService.Received(1).EmitirAsync(IdPedido, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmitirCommand_ElGuardadoFalla_NoEmite()
    {
        await SeleccionarConRenglonesAsync(1);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _sut.Renglones[0].Cantidad = 7;
        _pedidoService.CambiarCantidadesAsync(Arg.Any<CambiarCantidadesPedidoDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConflictoDeConcurrenciaException());

        await _sut.EmitirCommand.ExecuteAsync(null);

        await _pedidoService.DidNotReceive().EmitirAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        _dialogService.Received(1).MostrarAlerta("Pedido modificado en otra terminal", Arg.Any<string>());
    }

    [Fact]
    public async Task EmitirCommand_ElUsuarioNoConfirma_NoGuardaNiEmite()
    {
        await SeleccionarConRenglonesAsync(1);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        _sut.Renglones[0].Cantidad = 7;

        await _sut.EmitirCommand.ExecuteAsync(null);

        await _pedidoService.DidNotReceive().CambiarCantidadesAsync(Arg.Any<CambiarCantidadesPedidoDto>(), Arg.Any<CancellationToken>());
        await _pedidoService.DidNotReceive().EmitirAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        _sut.Renglones[0].Cantidad.Should().Be(7);
    }

    // ------------------------------------------------------------------ //
    // No perder cantidades sin guardar en silencio                          //
    // ------------------------------------------------------------------ //

    [Fact]
    public async Task PedidoSeleccionado_ConCantidadesSinGuardarYSinDescartar_VuelveAlPedidoAnteriorConSuEdicion()
    {
        await SeleccionarConRenglonesAsync(1);
        _dialogService.Confirmar("Cantidades sin guardar", Arg.Any<string>()).Returns(false);
        var fila = _sut.PedidoSeleccionado;
        _sut.Renglones[0].Cantidad = 7;

        _sut.PedidoSeleccionado = null;

        _sut.PedidoSeleccionado.Should().BeSameAs(fila, "el usuario eligió quedarse a guardar");

        // Los accesos a datos van en fila: al terminar este, también habría terminado una recarga del detalle.
        await _sut.CargarPedidosAsync();
        _sut.Renglones[0].Cantidad.Should().Be(7);
        _sut.HayCambiosSinGuardar.Should().BeTrue();
    }

    [Fact]
    public async Task PedidoSeleccionado_ConCantidadesSinGuardarYDescartando_CambiaYLimpiaElDetalle()
    {
        await SeleccionarConRenglonesAsync(1);
        _dialogService.Confirmar("Cantidades sin guardar", Arg.Any<string>()).Returns(true);
        _sut.Renglones[0].Cantidad = 7;

        _sut.PedidoSeleccionado = null;

        _sut.PedidoSeleccionado.Should().BeNull();
        _sut.Detalle.Should().BeNull();
        _sut.HayCambiosSinGuardar.Should().BeFalse();
    }

    [Fact]
    public async Task PedidoSeleccionado_SinCantidadesSinGuardar_NoPreguntaNada()
    {
        await SeleccionarConRenglonesAsync(1);

        _sut.PedidoSeleccionado = null;

        _dialogService.DidNotReceive().Confirmar("Cantidades sin guardar", Arg.Any<string>());
    }

    [Fact]
    public async Task CargarPedidos_ConCantidadesEnEdicion_LasConservaSinPreguntar()
    {
        // Una recarga de la lista (filtros, páginas) no es el usuario eligiendo otro pedido
        await SeleccionarConRenglonesAsync(1);
        var renglon = _sut.Renglones[0];
        renglon.Cantidad = 7;
        _dialogService.ClearReceivedCalls();

        await _sut.CargarPedidosAsync();

        _sut.Renglones.Single().Should().BeSameAs(renglon);
        renglon.Cantidad.Should().Be(7);
        _sut.HayCambiosSinGuardar.Should().BeTrue();
        _dialogService.DidNotReceive().Confirmar(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task QuitarRenglonCommand_ConCantidadesSinGuardar_AvisaQueSeDescartan()
    {
        await SeleccionarConRenglonesAsync(2);
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        _sut.Renglones[0].Cantidad = 7;

        await _sut.QuitarRenglonCommand.ExecuteAsync(_sut.Renglones[1]);

        _dialogService.Received(1).Confirmar("Quitar renglón", Arg.Is<string>(m => m.Contains("1 cambio(s) de cantidad sin guardar")));
    }

    [Fact]
    public async Task QuitarRenglonCommand_Confirmado_QuitaElRenglon()
    {
        await InicializarYSeleccionarAsync();
        _dialogService.Confirmar(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        await _sut.QuitarRenglonCommand.ExecuteAsync(_sut.Renglones.Single());

        await _pedidoService.Received(1).QuitarRenglonAsync(IdPedido, IdCatalogo, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CargarPedidos_PedidoSeleccionadoSigueEnLaPagina_ConservaLaSeleccionYRecargaElDetalle()
    {
        await InicializarYSeleccionarAsync();
        PrepararDetalle(EstadoPedidoEnum.Emitido);

        await _sut.CargarPedidosAsync();

        _sut.PedidoSeleccionado.Should().NotBeNull();
        _sut.PedidoSeleccionado!.IdPedido.Should().Be(IdPedido);
        await EsperarAsync(() => _sut.Detalle?.Estado == EstadoPedidoEnum.Emitido);
    }

    // ------------------------------------------------------------------ //
    // Enviar al proveedor (Track 4.3)                                     //
    // ------------------------------------------------------------------ //

    private static readonly byte[] PngDePrueba = [137, 80, 78, 71, 1, 2, 3];

    private PedidoParaEnvioDto PrepararEnvio(
        EstadoPedidoEnum estado = EstadoPedidoEnum.Emitido,
        string? telefono = "+54 9 11 4321-9876",
        int imagenes = 1,
        int renglones = 2)
    {
        var dto = new PedidoParaEnvioDto
        {
            IdPedido = IdPedido,
            RazonSocialProveedor = "Alfa Distribuidora",
            TelefonoProveedor = telefono,
            Estado = estado,
            Renglones = Enumerable.Range(0, renglones)
                .Select(i => new RenglonPedidoParaEnvioDto { CodigoProveedor = $"COD-{i}", Descripcion = $"Cuaderno {i}", Cantidad = 2 })
                .ToList()
        };
        _pedidoService.ObtenerParaEnvioAsync(IdPedido, Arg.Any<CancellationToken>()).Returns(dto);
        _pedidoService.GenerarImagenesAsync(Arg.Any<PedidoParaEnvioDto>(), Arg.Any<CancellationToken>())
            .Returns(Enumerable.Range(0, imagenes).Select(i => PngDePrueba.Append((byte)i).ToArray()).ToList());
        _dialogService.CopiarTexto(Arg.Any<string>()).Returns(true);
        _dialogService.CopiarImagen(Arg.Any<byte[]>()).Returns(true);
        _dialogService.AbrirEnlace(Arg.Any<Uri>()).Returns(true);
        return dto;
    }

    private async Task SeleccionarParaEnviarAsync(EstadoPedidoEnum estado, int renglones = 1)
    {
        PrepararListado(estado);
        PrepararDetalle(estado, renglones);
        await InicializarYSeleccionarAsync();
    }

    [Theory]
    [InlineData(EstadoPedidoEnum.Borrador, true)]
    [InlineData(EstadoPedidoEnum.Emitido, true)]
    [InlineData(EstadoPedidoEnum.Recibido, false)]
    [InlineData(EstadoPedidoEnum.Cancelado, false)]
    public async Task EnviarCommands_SegunEstado_SeHabilitanSoloEnBorradorYEmitido(EstadoPedidoEnum estado, bool esperado)
    {
        await SeleccionarParaEnviarAsync(estado);

        _sut.PuedeEnviarseAlProveedor.Should().Be(esperado);
        _sut.CopiarTextoCommand.CanExecute(null).Should().Be(esperado);
        _sut.GuardarImagenCommand.CanExecute(null).Should().Be(esperado);
        _sut.CopiarImagenCommand.CanExecute(null).Should().Be(esperado);
        _sut.EnviarTextoPorWhatsAppCommand.CanExecute(null).Should().Be(esperado);
        _sut.EnviarImagenPorWhatsAppCommand.CanExecute(null).Should().Be(esperado);
    }

    [Fact]
    public async Task EnviarCommands_SinRenglones_EstanDeshabilitados()
    {
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador, renglones: 0);

        _sut.CopiarTextoCommand.CanExecute(null).Should().BeFalse();
        _sut.EnviarImagenPorWhatsAppCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task EnviarCommands_ConCantidadesSinGuardar_EstanDeshabilitadosYSeRehabilitanAlRevertir()
    {
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador);

        _sut.Renglones[0].Cantidad = 9;
        _sut.CopiarTextoCommand.CanExecute(null).Should().BeFalse();
        _sut.EnviarTextoPorWhatsAppCommand.CanExecute(null).Should().BeFalse();

        _sut.Renglones[0].Cantidad = 2;
        _sut.CopiarTextoCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task CopiarTextoCommand_Emitido_CopiaElTextoComponidoYAvisa()
    {
        var dto = PrepararEnvio();
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.CopiarTextoCommand.ExecuteAsync(null);

        _dialogService.Received(1).CopiarTexto(TextoEnvioPedido.Componer(dto));
        _dialogService.Received(1).MostrarAviso(
            "Texto del pedido copiado: pegalo donde quieras enviarlo.", TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task CopiarTextoCommand_PortapapelesBloqueado_MuestraAlertaYNoPreguntaEmitir()
    {
        PrepararEnvio(EstadoPedidoEnum.Borrador);
        _dialogService.CopiarTexto(Arg.Any<string>()).Returns(false);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador);

        await _sut.CopiarTextoCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("No se pudo copiar", Arg.Is<string>(m => m.Contains("portapapeles")));
        _dialogService.DidNotReceive().MostrarAviso(Arg.Any<string>(), Arg.Any<TipoAvisoFlotanteEnum>(), Arg.Any<TimeSpan?>());
        _dialogService.DidNotReceive().Confirmar("Marcar como emitido", Arg.Any<string>());
    }

    [Fact]
    public async Task CopiarTextoCommand_PedidoInexistente_MuestraAlerta()
    {
        PrepararEnvio();
        _pedidoService.ObtenerParaEnvioAsync(IdPedido, Arg.Any<CancellationToken>()).Returns((PedidoParaEnvioDto?)null);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.CopiarTextoCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("Pedido no encontrado", Arg.Any<string>());
        _dialogService.DidNotReceive().CopiarTexto(Arg.Any<string>());
    }

    [Fact]
    public async Task CopiarTextoCommand_ErrorInesperado_MuestraErrorYNoCopia()
    {
        PrepararEnvio();
        _pedidoService.ObtenerParaEnvioAsync(IdPedido, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.CopiarTextoCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarError("Error inesperado", Arg.Any<string>());
        _dialogService.DidNotReceive().MostrarAlerta("Pedido no encontrado", Arg.Any<string>());
        _dialogService.DidNotReceive().CopiarTexto(Arg.Any<string>());
    }

    [Fact]
    public async Task GuardarImagenCommand_UsuarioCancelaElDialogo_NoGeneraNiGuardaNada()
    {
        PrepararEnvio();
        _dialogService.ElegirRutaImagen(Arg.Any<string>()).Returns((string?)null);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.GuardarImagenCommand.ExecuteAsync(null);

        _dialogService.Received(1).ElegirRutaImagen($"Pedido-{IdPedido}.png");
        await _pedidoService.DidNotReceive().GenerarImagenesAsync(Arg.Any<PedidoParaEnvioDto>(), Arg.Any<CancellationToken>());
        _dialogService.DidNotReceive().MostrarAviso(Arg.Any<string>(), Arg.Any<TipoAvisoFlotanteEnum>(), Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task GuardarImagenCommand_UnaImagen_LaEscribeEnLaRutaElegida()
    {
        PrepararEnvio(imagenes: 1);
        var carpeta = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            var ruta = Path.Combine(carpeta, "Pedido-12.png");
            _dialogService.ElegirRutaImagen(Arg.Any<string>()).Returns(ruta);
            await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

            await _sut.GuardarImagenCommand.ExecuteAsync(null);

            Directory.GetFiles(carpeta).Should().Equal(ruta);
            (await File.ReadAllBytesAsync(ruta)).Should().Equal(PngDePrueba.Append((byte)0));
            _dialogService.Received(1).MostrarAviso(Arg.Is<string>(m => m.Contains(ruta)), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact]
    public async Task GuardarImagenCommand_VariasImagenes_LasEscribeConSufijoNumerado()
    {
        PrepararEnvio(imagenes: 3);
        var carpeta = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            _dialogService.ElegirRutaImagen(Arg.Any<string>()).Returns(Path.Combine(carpeta, "Pedido-12.png"));
            await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

            await _sut.GuardarImagenCommand.ExecuteAsync(null);

            Directory.GetFiles(carpeta).Select(Path.GetFileName).Order().Should()
                .Equal("Pedido-12-1.png", "Pedido-12-2.png", "Pedido-12-3.png");
            _dialogService.Received(1).MostrarAviso(Arg.Is<string>(m => m.Contains("3 imágenes")), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact]
    public async Task GuardarImagenCommand_CarpetaInexistente_MuestraAlertaYNoPreguntaEmitir()
    {
        PrepararEnvio(EstadoPedidoEnum.Borrador);
        var ruta = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "no-existe", "Pedido-12.png");
        _dialogService.ElegirRutaImagen(Arg.Any<string>()).Returns(ruta);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador);

        await _sut.GuardarImagenCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("No se pudo guardar la imagen", Arg.Any<string>());
        _dialogService.DidNotReceive().Confirmar("Marcar como emitido", Arg.Any<string>());
    }

    [Fact]
    public async Task CopiarImagenCommand_UnaImagen_CopiaYAvisaConExito()
    {
        PrepararEnvio(imagenes: 1);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.CopiarImagenCommand.ExecuteAsync(null);

        _dialogService.Received(1).CopiarImagen(Arg.Is<byte[]>(b => b.SequenceEqual(PngDePrueba.Append((byte)0))));
        _dialogService.Received(1).MostrarAviso(
            "Imagen del pedido copiada: pegala con Ctrl+V.", TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task CopiarImagenCommand_VariasImagenes_CopiaLaPrimeraYAdvierte()
    {
        PrepararEnvio(imagenes: 3);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.CopiarImagenCommand.ExecuteAsync(null);

        _dialogService.Received(1).CopiarImagen(Arg.Is<byte[]>(b => b.SequenceEqual(PngDePrueba.Append((byte)0))));
        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.Contains("3 imágenes") && m.Contains("se copió la primera")),
            TipoAvisoFlotanteEnum.Advertencia,
            Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task EnviarTextoPorWhatsAppCommand_ConTelefonoInternacional_AbreElChatConElTexto()
    {
        var dto = PrepararEnvio(telefono: "+54 9 11 4321-9876");
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.EnviarTextoPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).AbrirEnlace(Arg.Is<Uri>(u =>
            u.AbsoluteUri.StartsWith("https://wa.me/5491143219876?text=", StringComparison.Ordinal) &&
            u.AbsoluteUri.Contains(Uri.EscapeDataString("Cuaderno 0"))));
        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => !m.Contains("Elegí el contacto")), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
        dto.IdPedido.Should().Be(IdPedido);
    }

    [Fact]
    public async Task EnviarTextoPorWhatsAppCommand_SinTelefonoInternacional_AbreElSelectorDeContactosYExplica()
    {
        PrepararEnvio(telefono: "011 4321-9876");
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.EnviarTextoPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).AbrirEnlace(Arg.Is<Uri>(u => u.AbsoluteUri.StartsWith("https://wa.me/?text=", StringComparison.Ordinal)));
        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.Contains("Elegí el contacto") && m.Contains("+54 9")), TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task EnviarTextoPorWhatsAppCommand_TextoDemasiadoLargo_CopiaElTextoYAbreElChatSinTexto()
    {
        var dto = PrepararEnvio(renglones: 400);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.EnviarTextoPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).CopiarTexto(TextoEnvioPedido.Componer(dto));
        _dialogService.Received(1).AbrirEnlace(Arg.Is<Uri>(u => u.AbsoluteUri == "https://wa.me/5491143219876"));
        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.StartsWith("El pedido es largo para el enlace: se copió el texto, pegalo en el chat con Ctrl+V.")),
            TipoAvisoFlotanteEnum.Exito,
            Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task EnviarTextoPorWhatsAppCommand_NoSePuedeAbrirElEnlace_MuestraAlertaYNoPreguntaEmitir()
    {
        PrepararEnvio(EstadoPedidoEnum.Borrador);
        _dialogService.AbrirEnlace(Arg.Any<Uri>()).Returns(false);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador);

        await _sut.EnviarTextoPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("No se pudo abrir WhatsApp", Arg.Any<string>());
        _dialogService.DidNotReceive().MostrarAviso(Arg.Any<string>(), Arg.Any<TipoAvisoFlotanteEnum>(), Arg.Any<TimeSpan?>());
        _dialogService.DidNotReceive().Confirmar("Marcar como emitido", Arg.Any<string>());
    }

    [Fact]
    public async Task EnviarImagenPorWhatsAppCommand_CopiaLaPrimeraImagenYAbreElChatSinTexto()
    {
        PrepararEnvio(imagenes: 1);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.EnviarImagenPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).CopiarImagen(Arg.Is<byte[]>(b => b.SequenceEqual(PngDePrueba.Append((byte)0))));
        _dialogService.Received(1).AbrirEnlace(Arg.Is<Uri>(u => u.AbsoluteUri == "https://wa.me/5491143219876"));
        _dialogService.Received(1).MostrarAviso(
            "Imagen copiada: pegala en el chat con Ctrl+V.", TipoAvisoFlotanteEnum.Exito, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task EnviarImagenPorWhatsAppCommand_VariasImagenes_AvisaConAdvertencia()
    {
        PrepararEnvio(imagenes: 2);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.EnviarImagenPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAviso(
            Arg.Is<string>(m => m.Contains("2 imágenes")), TipoAvisoFlotanteEnum.Advertencia, Arg.Any<TimeSpan?>());
    }

    [Fact]
    public async Task EnviarImagenPorWhatsAppCommand_PortapapelesBloqueado_NoAbreWhatsApp()
    {
        PrepararEnvio();
        _dialogService.CopiarImagen(Arg.Any<byte[]>()).Returns(false);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.EnviarImagenPorWhatsAppCommand.ExecuteAsync(null);

        _dialogService.Received(1).MostrarAlerta("No se pudo copiar", Arg.Any<string>());
        _dialogService.DidNotReceive().AbrirEnlace(Arg.Any<Uri>());
    }

    [Fact]
    public async Task EnviarCommands_Borrador_PreguntanSiMarcarComoEmitidoYEmitenSiConfirma()
    {
        PrepararEnvio(EstadoPedidoEnum.Borrador);
        _dialogService.Confirmar("Marcar como emitido", Arg.Any<string>()).Returns(true);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador);

        await _sut.CopiarTextoCommand.ExecuteAsync(null);

        _dialogService.Received(1).Confirmar(
            "Marcar como emitido",
            $"¿Ya le enviaste el pedido #{IdPedido} a Alfa Distribuidora? Si lo marcás como emitido, sus renglones ya no se pueden modificar.");
        await _pedidoService.Received(1).EmitirAsync(IdPedido, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnviarCommands_BorradorYUsuarioNoConfirma_NoEmite()
    {
        PrepararEnvio(EstadoPedidoEnum.Borrador);
        _dialogService.Confirmar("Marcar como emitido", Arg.Any<string>()).Returns(false);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Borrador);

        await _sut.CopiarImagenCommand.ExecuteAsync(null);

        await _pedidoService.DidNotReceive().EmitirAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnviarCommands_Emitido_NoPreguntanSiMarcarComoEmitido()
    {
        PrepararEnvio(EstadoPedidoEnum.Emitido);
        await SeleccionarParaEnviarAsync(EstadoPedidoEnum.Emitido);

        await _sut.CopiarTextoCommand.ExecuteAsync(null);

        _dialogService.DidNotReceive().Confirmar("Marcar como emitido", Arg.Any<string>());
        await _pedidoService.DidNotReceive().EmitirAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }
}
