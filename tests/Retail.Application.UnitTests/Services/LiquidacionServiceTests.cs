using FluentAssertions;
using FluentValidation;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Liquidaciones;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class LiquidacionServiceTests
{
    private const int IdCliente = 5;
    private const int IdTurno = 6;
    private const int IdUsuario = 7;
    private const int IdTerminal = 1;
    private const int IdLiquidacion = 40;

    private readonly ILiquidacionQueryService _consultas = Substitute.For<ILiquidacionQueryService>();
    private readonly RepositorioEnMemoria<LiquidacionCuentaCorriente> _liquidaciones = new();
    private readonly RepositorioEnMemoria<Venta> _ventas = new();
    private readonly RepositorioEnMemoria<Cliente> _clientes = new();
    private readonly RepositorioEnMemoria<TurnoCaja> _turnos = new();
    private readonly RepositorioEnMemoria<Terminal> _terminales = new();
    private readonly RepositorioEnMemoria<ConfiguracionComercial> _configuraciones = new();
    private readonly RepositorioEnMemoria<ComprobanteFiscal> _comprobantes = new();
    private readonly IBloqueoCuentaCorriente _bloqueo = Substitute.For<IBloqueoCuentaCorriente>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IFiscalService _fiscal = Substitute.For<IFiscalService>();
    private readonly ITicketPrinterService _impresora = Substitute.For<ITicketPrinterService>();
    private readonly Cliente _cliente;
    private readonly TurnoCaja _turno;
    private readonly Terminal _terminal;
    private readonly LiquidacionService _sut;

    public LiquidacionServiceTests()
    {
        _cliente = ClientesDePrueba.Crear(IdCliente, tieneCuentaCorriente: true, limiteCredito: 100_000m, saldoCuentaCorriente: 1500m);
        _clientes.Con(_cliente);

        _turno = TurnoCaja.Abrir(IdUsuario, IdTerminal, 0m);
        _turno.Id = IdTurno;
        _turnos.Con(_turno);

        _terminal = Terminal.Crear("Mostrador 1", "PC-1");
        _terminal.Id = IdTerminal;
        _terminal.AsignarPuntoVenta(3);
        _terminales.Con(_terminal);

        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarDatosFiscales(CondicionFiscalEmisorEnum.ResponsableInscripto, "20123456786");
        _configuraciones.Con(configuracion);

        Pendientes(Pendiente(1, 1000m, 1200m), Pendiente(2, 500m, 550m));

        // Como SQL Server: la liquidación recibe su identificador al guardar.
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            foreach (var liquidacion in _liquidaciones.Entidades)
            {
                liquidacion.Id = IdLiquidacion;
            }

            return Task.FromResult(1);
        });

        _sut = new LiquidacionService(
            _consultas, _liquidaciones, _ventas, _clientes, _turnos, _terminales, _configuraciones, _comprobantes, _bloqueo,
            _unitOfWork, _fiscal, _impresora, new LiquidarCuentaValidator(),
            new PresupuestoEmisionFiscal(TimeSpan.FromSeconds(12)), RelojDePrueba.EnQuinceDeOctubre());
    }

    [Fact]
    public async Task ObtenerPendientesAsync_ConPagosAnteriores_InformaAmbosImportesYLoPagadoACuenta()
    {
        // Arrange: debe 1500 en ventas y su saldo es 1200, así que ya pagó 300
        _cliente.SaldoCuentaCorriente = 1200m;

        // Act
        var cuenta = await _sut.ObtenerPendientesAsync(IdCliente);

        // Assert
        cuenta.ACuenta.Should().Be(300m);
        cuenta.Ventas.Select(v => v.ImporteOriginal).Should().Equal(1000m, 500m);
        cuenta.Ventas.Select(v => v.ImporteActualizado).Should().Equal(1200m, 550m);
        cuenta.PuedeFacturar.Should().BeTrue();
    }

    [Fact]
    public async Task LiquidarAsync_PreciosActualizados_CobraElTotalDeHoyYDejaElSaldoEnCero()
    {
        // Act
        var resultado = await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 1750m));

        // Assert
        resultado.Total.Should().Be(1750m);
        resultado.Ajuste.Should().Be(250m);
        resultado.Cobrado.Should().Be(1750m);
        _cliente.SaldoCuentaCorriente.Should().Be(0m);
        _turno.SaldoTeoricoEfectivo.Should().Be(1750m);
        _ventas.Entidades.Should().OnlyContain(v => v.CuentaCorrienteCanceladaEn != null);
        _liquidaciones.Entidades.Should().ContainSingle();
    }

    [Fact]
    public async Task LiquidarAsync_PreciosOriginales_CobraLoCargadoEnLaCuenta()
    {
        var resultado = await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m));

        resultado.Ajuste.Should().Be(0m);
        _cliente.SaldoCuentaCorriente.Should().Be(0m);
        _turno.SaldoTeoricoEfectivo.Should().Be(1500m);
    }

    [Fact]
    public async Task LiquidarAsync_UnaSolaVenta_LaOtraSiguePendienteYEnElSaldo()
    {
        await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 1200m, ventas: [1]));

        _cliente.SaldoCuentaCorriente.Should().Be(500m);
        _ventas.Entidades.Single(v => v.Id == 2).CuentaCorrienteCanceladaEn.Should().BeNull();
    }

    [Fact]
    public async Task LiquidarAsync_PagosACuentaCubrenTodo_NoRegistraCobranzaNiTocaLaCaja()
    {
        // Arrange
        _cliente.SaldoCuentaCorriente = 0m;

        // Act
        var resultado = await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, aCobrar: 0m));

        // Assert
        resultado.Cobrado.Should().Be(0m);
        resultado.ACuentaAplicado.Should().Be(1500m);
        resultado.MedioPago.Should().BeNull();
        _turno.SaldoTeoricoEfectivo.Should().Be(0m);
        _cliente.SaldoCuentaCorriente.Should().Be(0m);
    }

    [Fact]
    public async Task LiquidarAsync_ElPrecioCambioDesdeQueSeMostro_NoGuardaNada()
    {
        // Act: el operador vio 1700 y ahora son 1750
        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 1700m));

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*importes cambiaron*");
        await NoSeGuardoNadaAsync();
    }

    [Fact]
    public async Task LiquidarAsync_VentaYaCancelada_NoGuardaNada()
    {
        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, ventas: [1, 99]));

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*ya no está pendiente*");
        await NoSeGuardoNadaAsync();
    }

    [Fact]
    public async Task LiquidarAsync_OtraTerminalGanaLaCarrera_InformaQueLaVentaYaNoEstaPendiente()
    {
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new RestriccionDeUnicidadException("UX_LIQUIDACIONES_CC_VENTAS_id_venta", new InvalidOperationException()));

        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m));

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*ya no está pendiente*");
    }

    [Fact]
    public async Task LiquidarAsync_TurnoDeOtraPersona_LanzaTurnoAjeno()
    {
        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m) with { IdUsuario = 99 });

        await accion.Should().ThrowAsync<TurnoAjenoException>();
        await NoSeGuardoNadaAsync();
    }

    [Fact]
    public async Task LiquidarAsync_TurnoCerrado_LanzaCajaCerrada()
    {
        _turno.CerrarConArqueoCiego(0m, 0m);

        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m));

        await accion.Should().ThrowAsync<CajaCerradaException>();
    }

    [Fact]
    public async Task LiquidarAsync_ConFactura_CreaUnSoloComprobantePorElTotalYLoEmite()
    {
        // Arrange
        _fiscal.EmitirPorLiquidacionAsync(IdLiquidacion, Arg.Any<CancellationToken>()).Returns(ComprobanteAutorizado());

        // Act
        var resultado = await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Actualizado, 1750m, facturar: true));

        // Assert
        var comprobante = _comprobantes.Entidades.Should().ContainSingle().Subject;
        comprobante.IdLiquidacion.Should().Be(IdLiquidacion);
        comprobante.IdVenta.Should().BeNull();
        comprobante.ImporteTotal.Should().Be(1750m);
        comprobante.PuntoVenta.Should().Be(3);
        resultado.DatosFiscales!.Comprobante.Cae.Should().Be("74123456789012");
        await _unitOfWork.Received(1).CommitTransactionAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LiquidarAsync_ArcaFalla_ElCobroQuedaHechoYElComprobantePendiente()
    {
        // Arrange
        _fiscal.EmitirPorLiquidacionAsync(IdLiquidacion, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("sin red"));

        // Act
        var resultado = await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, facturar: true));

        // Assert
        resultado.Cobrado.Should().Be(1500m);
        resultado.DatosFiscales!.Comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        _comprobantes.Entidades.Should().ContainSingle();
    }

    [Fact]
    public async Task LiquidarAsync_FallaAlGuardarLaFactura_RevierteLaTransaccion()
    {
        _unitOfWork.CommitTransactionAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("base caída"));

        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, facturar: true));

        await accion.Should().ThrowAsync<InvalidOperationException>();
        await _unitOfWork.Received(1).RollbackTransactionAsync(Arg.Any<CancellationToken>());
        await _fiscal.DidNotReceiveWithAnyArgs().EmitirPorLiquidacionAsync(default, default);
    }

    [Fact]
    public async Task LiquidarAsync_TerminalSinPuntoDeVenta_LoInformaAntesDeCobrar()
    {
        var sinPuntoDeVenta = Terminal.Crear("Mostrador 1", "PC-1");
        sinPuntoDeVenta.Id = IdTerminal;
        _terminales.Quitar(_terminal).Con(sinPuntoDeVenta);

        var accion = () => _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, facturar: true));

        await accion.Should().ThrowAsync<TerminalSinPuntoVentaException>();
        _cliente.SaldoCuentaCorriente.Should().Be(1500m);
        await NoSeGuardoNadaAsync();
    }

    [Fact]
    public async Task LiquidarAsync_LiberaElBloqueoDeLaCuentaAntesDeEmitir()
    {
        // Arrange
        var bloqueo = new BloqueoEspia();
        bool liberadoAlEmitir = false;
        _bloqueo.AdquirirAsync(IdCliente, Arg.Any<CancellationToken>()).Returns(bloqueo);
        _fiscal.EmitirPorLiquidacionAsync(IdLiquidacion, Arg.Any<CancellationToken>()).Returns(_ =>
        {
            liberadoAlEmitir = bloqueo.Liberado;
            return ComprobanteAutorizado();
        });

        // Act
        await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, facturar: true));

        // Assert
        liberadoAlEmitir.Should().BeTrue();
    }

    [Fact]
    public async Task LiquidarAsync_FallaLaImpresora_NoInvalidaElCobro()
    {
        _impresora.ImprimirLiquidacionAsync(Arg.Any<LiquidacionDto>(), Arg.Any<CancellationToken>()).ThrowsAsync(new IOException("sin papel"));

        var resultado = await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m) with { Imprimir = true });

        resultado.IdLiquidacion.Should().Be(IdLiquidacion);
    }

    [Theory]
    [InlineData((ModoPrecioLiquidacionEnum)0, MedioPagoEnum.Efectivo, 1)]
    [InlineData(ModoPrecioLiquidacionEnum.Original, MedioPagoEnum.CuentaCorriente, 1)]
    [InlineData(ModoPrecioLiquidacionEnum.Original, MedioPagoEnum.Efectivo, 0)]
    [InlineData(ModoPrecioLiquidacionEnum.Original, MedioPagoEnum.Efectivo, 2)]
    public async Task LiquidarAsync_DatosInvalidos_LanzaValidationException(ModoPrecioLiquidacionEnum modo, MedioPagoEnum medio, int repeticiones)
    {
        var dto = Dto(modo, 1000m, ventas: Enumerable.Repeat(1, repeticiones).ToArray()) with { MedioPago = medio };

        var accion = () => _sut.LiquidarAsync(dto);

        await accion.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task ReimprimirAsync_ConFacturaAutorizada_ImprimeConElCae()
    {
        // Arrange
        await _sut.LiquidarAsync(Dto(ModoPrecioLiquidacionEnum.Original, 1500m, facturar: true));
        var comprobante = _comprobantes.Entidades[0];
        var ahora = new DateTime(2026, 10, 15, 15, 0, 0, DateTimeKind.Utc);
        comprobante.ReservarNumero(9, ahora);
        comprobante.Autorizar("74123456789012", new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 15), ahora);

        // Act
        await _sut.ReimprimirAsync(IdLiquidacion);

        // Assert
        await _impresora.Received(1).ImprimirLiquidacionAsync(
            Arg.Is<LiquidacionDto>(l => l.Total == 1500m && l.DatosFiscales!.Comprobante.Cae == "74123456789012"),
            Arg.Any<CancellationToken>());
    }

    private sealed class BloqueoEspia : IAsyncDisposable
    {
        public bool Liberado { get; private set; }

        public ValueTask DisposeAsync()
        {
            Liberado = true;
            return ValueTask.CompletedTask;
        }
    }

    private async Task NoSeGuardoNadaAsync()
    {
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await _unitOfWork.DidNotReceiveWithAnyArgs().CommitTransactionAsync(default);
        _liquidaciones.Entidades.Should().BeEmpty();
        _unitOfWork.Received().DescartarCambios();
    }

    private void Pendientes(params VentaALiquidar[] ventas)
    {
        _consultas.ObtenerPendientesAsync(IdCliente, Arg.Any<CancellationToken>()).Returns(ventas);
        foreach (var pendiente in ventas)
        {
            var venta = Venta.Registrar(IdTurno, IdUsuario, IdCliente);
            venta.Id = pendiente.IdVenta;
            _ventas.Con(venta);
        }
    }

    private static VentaALiquidar Pendiente(int idVenta, decimal original, decimal hoy)
    {
        var articulo = new ArticuloALiquidar(idVenta, $"Artículo {idVenta}", 1, original, null, original, hoy, TratamientoIvaEnum.Gravado21);
        return new VentaALiquidar(idVenta, new DateTime(2026, 10, idVenta, 12, 0, 0, DateTimeKind.Utc), original, original, null, 0m, false, [articulo]);
    }

    private static LiquidarCuentaDto Dto(
        ModoPrecioLiquidacionEnum modo, decimal total, decimal? aCobrar = null, int[]? ventas = null, bool facturar = false)
    {
        return new LiquidarCuentaDto
        {
            IdCliente = IdCliente,
            IdTurno = IdTurno,
            IdUsuario = IdUsuario,
            IdsVentas = ventas ?? [1, 2],
            ModoPrecio = modo,
            TotalVisto = total,
            ACobrarVisto = aCobrar ?? total,
            MedioPago = MedioPagoEnum.Efectivo,
            Facturar = facturar,
            Imprimir = false
        };
    }

    private static ComprobanteFiscalDto ComprobanteAutorizado()
    {
        var ahora = new DateTime(2026, 10, 15, 15, 0, 0, DateTimeKind.Utc);
        var comprobante = ComprobanteFiscal.CrearParaLiquidacion(
            IdLiquidacion, TipoComprobanteFiscalEnum.FacturaA, 3, ReceptorFiscal.Desde(ClientesDePrueba.Crear(IdCliente)), 1750m);
        comprobante.ReservarNumero(9, ahora);
        comprobante.Autorizar("74123456789012", new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 15), ahora);
        return FiscalService.Mapear(comprobante);
    }
}
