using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Orquestación de la emisión fiscal (Módulo 5.2, F2): cada fila de la sección 6.2 del plan, la conciliación de la
/// sección 8.2 y el reintento en lote de la sección 8.3. ARCA se simula con NSubstitute sobre <see cref="IArcaClient"/>;
/// los repositorios son listas en memoria que evalúan los predicados de verdad.
/// </summary>
public class FiscalServiceTests
{
    private const string Cuit = "20123456786";
    private const string Cae = "74123456789012";
    private const int IdGerente = 1;
    private const int IdEncargado = 2;
    private const int IdCajero = 3;
    private const int IdTerminalLocal = 5;
    private const int PuntoVentaLocal = 7;
    private const int IdArticulo = 10;
    private const int PuntoVenta = 1;
    private const decimal Total = 2000m;
    private static readonly DateOnly VencimientoCae = new(2026, 10, 25);
    private static readonly DateOnly Hoy = new(2026, 10, 15);

    private readonly RepositorioEnMemoria<ComprobanteFiscal> _comprobantes = new();
    private readonly RepositorioEnMemoria<Venta> _ventas = new();
    private readonly RepositorioEnMemoria<LiquidacionCuentaCorriente> _liquidaciones = new();
    private readonly RepositorioEnMemoria<Articulo> _articulos = new();
    private readonly RepositorioEnMemoria<Cliente> _clientes = new();
    private readonly RepositorioEnMemoria<ConfiguracionComercial> _configuraciones = new();
    private readonly RepositorioEnMemoria<Usuario> _usuarios = new();
    private readonly RepositorioEnMemoria<Terminal> _terminales = new();
    private readonly ITurnoQueryService _turnos = Substitute.For<ITurnoQueryService>();
    private readonly ITerminalLocal _terminalLocal = Substitute.For<ITerminalLocal>();
    private readonly IComprobanteFiscalQueryService _consultas = Substitute.For<IComprobanteFiscalQueryService>();
    private readonly IArcaClient _arca = Substitute.For<IArcaClient>();
    private readonly IBloqueoCuentaCorriente _bloqueo = Substitute.For<IBloqueoCuentaCorriente>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly List<string> _registro = [];
    private readonly List<SolicitudCaeDto> _solicitudes = [];
    private readonly FiscalService _sut;
    private int _ultimoAutorizado = 41;

    public FiscalServiceTests()
    {
        _configuraciones.Con(ConfiguracionConCuit(CondicionFiscalEmisorEnum.ResponsableInscripto));
        _articulos.Con(new Articulo { Id = IdArticulo, Descripcion = "Cuaderno", PrecioVenta = 1000m });
        _usuarios.Con(
            CrearUsuario(IdGerente, RolUsuarioEnum.Gerente),
            CrearUsuario(IdEncargado, RolUsuarioEnum.Encargado),
            CrearUsuario(IdCajero, RolUsuarioEnum.Cajero));

        // La terminal de esta PC tiene un punto de venta distinto del de los comprobantes de prueba (VF-12).
        _terminales.Con(CrearTerminal(IdTerminalLocal, PuntoVentaLocal));
        _terminalLocal.IdTerminal.Returns(IdTerminalLocal);

        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(ci =>
        {
            _registro.Add("guardar");
            return Task.FromResult(1);
        });

        // Por defecto, ARCA funciona: el talonario avanza solo y autoriza el número pedido.
        _arca.ObtenerUltimoAutorizadoAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TipoComprobanteFiscalEnum>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new ResultadoUltimoAutorizadoDto { Exitoso = true, Numero = _ultimoAutorizado++ }));
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var solicitud = ci.Arg<SolicitudCaeDto>();
            _solicitudes.Add(solicitud);
            _registro.Add($"enviar:{solicitud.PuntoVenta}-{solicitud.Numero}");
            return Task.FromResult(Autorizado(solicitud.Numero));
        });
        _arca.ConsultarComprobanteAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TipoComprobanteFiscalEnum>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _registro.Add($"consultar:{ci.ArgAt<int>(1)}-{ci.ArgAt<int>(3)}");
                return Task.FromResult(Indeterminado());
            });

        _sut = new FiscalService(
            _comprobantes,
            _ventas,
            _liquidaciones,
            _articulos,
            _clientes,
            _configuraciones,
            _usuarios,
            _terminales,
            _consultas,
            _turnos,
            _terminalLocal,
            _arca,
            _bloqueo,
            _unitOfWork,
            new PresupuestoEmisionFiscal(TimeSpan.FromSeconds(12)),
            RelojDePrueba.EnQuinceDeOctubre());
    }

    // ---------- EmitirAsync: resultados de la solicitud (sección 6.2) ----------

    [Fact]
    public async Task EmitirAsync_VentaSinComprobante_DevuelveNullSinLlamarAArca()
    {
        var resultado = await _sut.EmitirAsync(idVenta: 99);

        resultado.Should().BeNull();
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
        _unitOfWork.Received(1).DescartarCambios();
    }

    [Fact]
    public async Task EmitirAsync_ComprobanteYaAutorizado_LoDevuelveSinLlamarAArca()
    {
        var comprobante = AgregarComprobante(id: 1, idVenta: 1);
        comprobante.ReservarNumero(40, AhoraUtc());
        comprobante.Autorizar(Cae, VencimientoCae, Hoy, AhoraUtc());

        var resultado = await _sut.EmitirAsync(1);

        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.Cae.Should().Be(Cae);
        await _arca.DidNotReceiveWithAnyArgs().ObtenerUltimoAutorizadoAsync(default!, default, default, default);
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task EmitirAsync_ArcaAutoriza_ReservaYGuardaElNumeroAntesDeEnviarYLuegoAutoriza()
    {
        // Arrange
        var comprobante = AgregarComprobante(id: 1, idVenta: 1);
        EstadoComprobanteFiscalEnum? estadoAlEnviar = null;
        int? numeroAlEnviar = null;
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            var solicitud = ci.Arg<SolicitudCaeDto>();
            estadoAlEnviar = comprobante.Estado;
            numeroAlEnviar = comprobante.NumeroComprobante;
            _registro.Add("enviar");
            return Task.FromResult(Autorizado(solicitud.Numero));
        });

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert: registro de intención (FE-12): guardado con el número ANTES de la solicitud
        _registro.Should().Equal("guardar", "enviar", "guardar");
        estadoAlEnviar.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        numeroAlEnviar.Should().Be(42);

        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.NumeroComprobante.Should().Be(42);
        resultado.NumeroFormateado.Should().Be("00001-00000042");
        resultado.Cae.Should().Be(Cae);
        resultado.FechaVtoCae.Should().Be(VencimientoCae);
        resultado.FechaComprobante.Should().Be(Hoy);
        _unitOfWork.Received(1).DescartarCambios();
    }

    [Fact]
    public async Task EmitirAsync_ArcaAutoriza_ArmaLaSolicitudConElCuitElDesgloseYElReceptorDeLaVenta()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);

        // Act
        await _sut.EmitirAsync(1);

        // Assert
        var solicitud = _solicitudes.Should().ContainSingle().Subject;
        solicitud.CuitEmisor.Should().Be(Cuit);
        solicitud.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        solicitud.PuntoVenta.Should().Be(PuntoVenta);
        solicitud.Numero.Should().Be(42);
        solicitud.FechaComprobante.Should().Be(Hoy);
        solicitud.IncluyeServicios.Should().BeFalse();
        solicitud.Receptor.EsAnonimo.Should().BeTrue();
        solicitud.Desglose.ImporteTotal.Should().Be(Total);
        solicitud.Desglose.ImporteNetoGravado.Should().Be(1652.89m);
        solicitud.Desglose.ImporteIva.Should().Be(347.11m);
        await _arca.Received(1).ObtenerUltimoAutorizadoAsync(
            Cuit,
            PuntoVenta,
            TipoComprobanteFiscalEnum.FacturaB,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmitirAsync_AlgunRenglonEsServicio_InformaIncluyeServicios()
    {
        // Arrange: el artículo del renglón es un servicio dado de baja (la venta ya lo incluyó)
        var servicio = new Articulo { Id = 11, Descripcion = "Anillado", PrecioVenta = 1000m, EsServicio = true };
        servicio.MarkAsDeleted();
        _articulos.Con(servicio);
        AgregarVenta(id: 1, (11, 2, 1000m, TratamientoIvaEnum.Gravado21));
        AgregarComprobante(id: 1, idVenta: 1, crearVenta: false);

        // Act
        await _sut.EmitirAsync(1);

        // Assert
        _solicitudes.Should().ContainSingle().Which.IncluyeServicios.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirAsync_ArcaRechaza_QuedaRechazadoSinNumeroYConElMotivo()
    {
        // Arrange
        var comprobante = AgregarComprobante(id: 1, idVenta: 1);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.Rechazado, "Documento del receptor inválido"));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
        resultado.NumeroComprobante.Should().BeNull();
        resultado.MotivoUltimoError.Should().Be("Documento del receptor inválido");
        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
        await _arca.DidNotReceiveWithAnyArgs().ConsultarComprobanteAsync(default!, default, default, default, default);
    }

    [Fact]
    public async Task EmitirAsync_LaSolicitudNoLlegoAlSidecar_LiberaElNumeroYVuelveAPendiente()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.NoEnviado, "Conexión rechazada"));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        resultado.NumeroComprobante.Should().BeNull();
        resultado.MotivoUltimoError.Should().Be("Conexión rechazada");
    }

    [Fact]
    public async Task EmitirAsync_ResultadoIncierto_QuedaInciertoConSuNumeroReservado()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.Incierto, "Tiempo de espera agotado"));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.NumeroComprobante.Should().Be(42);
        resultado.MotivoUltimoError.Should().Be("Tiempo de espera agotado");
        resultado.CantidadIntentos.Should().Be(2);
    }

    [Fact]
    public async Task EmitirAsync_AutorizadoConOtroNumero_QuedaIncierto()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>()).Returns(Autorizado(numero: 99));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.NumeroComprobante.Should().Be(42);
        resultado.MotivoUltimoError.Should().Contain("Anomalía").And.Contain("99");
    }

    // ---------- 10016: el número ocupado nunca es un rechazo (FE-14) ----------

    [Fact]
    public async Task EmitirAsync_NumeroOcupadoYLaConsultaLoEncuentraConLosMismosDatos_Autoriza()
    {
        // Arrange: otro proceso (otra PC) autorizó el 42 para esta misma venta
        AgregarComprobante(id: 1, idVenta: 1);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.NumeroOcupado, "Error 10016"));
        ConsultaDevuelve(Existe(Total));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.Cae.Should().Be(Cae);
        resultado.NumeroComprobante.Should().Be(42);
        await _arca.Received(1).SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmitirAsync_NumeroOcupadoYLaConsultaDiceQueNoExiste_NoReenviaYQuedaIncierto()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.NumeroOcupado, "Error 10016"));
        ConsultaDevuelve(new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.NoExiste });

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert: se consultó una sola vez y se envió una sola vez: sin bucle
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.NumeroComprobante.Should().Be(42);
        resultado.MotivoUltimoError.Should().Contain("42").And.Contain("se reintentará");
        await _arca.Received(1).SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>());
        await _arca.Received(1).ConsultarComprobanteAsync(
            Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TipoComprobanteFiscalEnum>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    // ---------- Conciliación de un incierto (sección 8.2) ----------

    [Fact]
    public async Task EmitirAsync_IncertoQueLaConsultaEncuentra_AutorizaSinEmitirDeNuevo()
    {
        // Arrange
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        ConsultaDevuelve(Existe(Total, fechaComprobante: new DateOnly(2026, 10, 14)));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.Cae.Should().Be(Cae);
        resultado.FechaComprobante.Should().Be(new DateOnly(2026, 10, 14));
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
        await _arca.DidNotReceiveWithAnyArgs().ObtenerUltimoAutorizadoAsync(default!, default, default, default);
    }

    [Fact]
    public async Task EmitirAsync_IncertoConsultaSinFechaDeComprobante_UsaLaFechaDeHoy()
    {
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        ConsultaDevuelve(Existe(Total, fechaComprobante: null));

        var resultado = await _sut.EmitirAsync(1);

        resultado!.FechaComprobante.Should().Be(Hoy);
    }

    [Fact]
    public async Task EmitirAsync_IncertoQueNoExiste_ReenviaElMismoNumeroConDatosIdenticos()
    {
        // Arrange
        var comprobante = AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        ConsultaDevuelve(new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.NoExiste });

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.NumeroComprobante.Should().Be(42);
        var solicitud = _solicitudes.Should().ContainSingle().Subject;
        solicitud.Numero.Should().Be(42);
        solicitud.Receptor.Should().BeSameAs(comprobante.Receptor);
        _registro.Should().ContainInOrder("consultar:1-42", "enviar:1-42");
        await _arca.DidNotReceiveWithAnyArgs().ObtenerUltimoAutorizadoAsync(default!, default, default, default);
    }

    [Fact]
    public async Task EmitirAsync_IncertoReenviadoQueArcaRechaza_QuedaRechazado()
    {
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        ConsultaDevuelve(new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.NoExiste });
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.Rechazado, "Importe inválido"));

        var resultado = await _sut.EmitirAsync(1);

        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
        resultado.NumeroComprobante.Should().BeNull();
    }

    [Fact]
    public async Task EmitirAsync_IncertoReenviadoQueDaNumeroOcupado_ConsultaUnaVezMasYNoReenvia()
    {
        // Arrange: la consulta dice "no existe", el reenvío dice 10016 y la segunda consulta vuelve a decir "no existe"
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        ConsultaDevuelve(new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.NoExiste });
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.NumeroOcupado, "Error 10016"));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        await _arca.Received(1).SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>());
        await _arca.Received(2).ConsultarComprobanteAsync(
            Arg.Any<string>(), Arg.Any<int>(), Arg.Any<TipoComprobanteFiscalEnum>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EmitirAsync_IncertoQueExisteConImporteDistinto_RegistraLaAnomaliaYSigueIncierto()
    {
        // Arrange
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        ConsultaDevuelve(Existe(importeTotal: 999m));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.Cae.Should().BeNull();
        resultado.MotivoUltimoError.Should().StartWith("Anomalía: el número 42 está autorizado en ARCA con otros datos")
            .And.Contain("999,00")
            .And.Contain("2.000,00")
            .And.Contain("portal de ARCA");
    }

    [Fact]
    public async Task EmitirAsync_IncertoQueExisteConOtroDocumento_RegistraLaAnomaliaYSigueIncierto()
    {
        // Arrange: el comprobante propio es para un cliente identificado con DNI
        var cliente = ClientesDePrueba.Crear(
            id: 5,
            razonSocialONombre: "Juan Pérez",
            tipoDocumento: TipoDocumentoEnum.Dni,
            numeroDocumento: "30123456",
            condicionIva: CondicionIvaEnum.ConsumidorFinal);
        var comprobante = AgregarComprobante(
            id: 1,
            idVenta: 1,
            tipo: TipoComprobanteFiscalEnum.FacturaB,
            receptor: ReceptorFiscal.Desde(cliente));
        comprobante.ReservarNumero(42, AhoraUtc());
        ConsultaDevuelve(Existe(Total, tipoDocumento: TipoDocumentoEnum.Dni, numeroDocumento: "99999999"));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.MotivoUltimoError.Should().Contain("Anomalía");
    }

    [Fact]
    public async Task EmitirAsync_IncertoYLaConsultaEsIndeterminada_SigueIncierto()
    {
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);

        var resultado = await _sut.EmitirAsync(1);

        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.NumeroComprobante.Should().Be(42);
        resultado.MotivoUltimoError.Should().Be("No se pudo consultar el comprobante a ARCA.");
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    // ---------- Talonario limpio (FE-13) y fallas previas a la reserva ----------

    [Fact]
    public async Task EmitirAsync_ElTalonarioTieneOtroIncierto_LoConciliaAntesDeReservar()
    {
        // Arrange
        var anterior = AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        var nuevo = AgregarComprobante(id: 2, idVenta: 2);
        _ultimoAutorizado = 42;
        ConsultaDevuelve(Existe(Total));

        // Act
        var resultado = await _sut.EmitirAsync(2);

        // Assert
        anterior.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        nuevo.NumeroComprobante.Should().Be(43);
        _registro.Should().ContainInOrder("consultar:1-42", "enviar:1-43");
    }

    [Fact]
    public async Task EmitirAsync_ElOtroIncierotSigueSinResolver_NoReservaNumero()
    {
        // Arrange: la consulta del anterior es indeterminada
        AgregarIncierto(id: 1, idVenta: 1, numero: 42);
        var nuevo = AgregarComprobante(id: 2, idVenta: 2);

        // Act
        var resultado = await _sut.EmitirAsync(2);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        resultado.NumeroComprobante.Should().BeNull();
        resultado.MotivoUltimoError.Should().Be("El talonario tiene comprobantes sin conciliar: se reintentará cuando se resuelvan.");
        nuevo.CantidadIntentos.Should().Be(1);
        await _arca.DidNotReceiveWithAnyArgs().ObtenerUltimoAutorizadoAsync(default!, default, default, default);
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task EmitirAsync_IncertosDeOtroTalonario_NoBloquean()
    {
        // Arrange: el incierto es de otro punto de venta
        AgregarIncierto(id: 1, idVenta: 1, numero: 42, puntoVenta: 2);
        AgregarComprobante(id: 2, idVenta: 2);

        // Act
        var resultado = await _sut.EmitirAsync(2);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        await _arca.DidNotReceiveWithAnyArgs().ConsultarComprobanteAsync(default!, default, default, default, default);
    }

    [Fact]
    public async Task EmitirAsync_FallaLaConsultaDelUltimoAutorizado_QuedaPendienteSinReservarNumero()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        _arca.ObtenerUltimoAutorizadoAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TipoComprobanteFiscalEnum>(),
                Arg.Any<CancellationToken>())
            .Returns(new ResultadoUltimoAutorizadoDto { Exitoso = false, Motivo = "Sin conexión" });

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        resultado.NumeroComprobante.Should().BeNull();
        resultado.MotivoUltimoError.Should().Be("Sin conexión");
        resultado.CantidadIntentos.Should().Be(1);
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task EmitirAsync_OtroProcesoReservoElMismoNumero_NoEnviaYDejaElMotivo()
    {
        // Arrange: el índice único rechaza el guardado de la reserva
        AgregarComprobante(id: 1, idVenta: 1);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<int>(new RestriccionDeUnicidadException()), Task.FromResult(1));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.MotivoUltimoError.Should().Be("Otro proceso reservó el mismo número; se reintentará.");
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task EmitirAsync_ConflictoDeConcurrenciaAlGuardar_DevuelveElEstadoActualSinLanzar()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ConflictoDeConcurrenciaException());

        // Act
        var accion = async () => await _sut.EmitirAsync(1);

        // Assert
        var resultado = (await accion.Should().NotThrowAsync()).Subject;
        resultado.Should().NotBeNull();
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task EmitirAsync_SinCuitCargado_RegistraQueFaltaLaConfiguracionSinLlamarAArca()
    {
        // Arrange
        _configuraciones.Entidades[0].Should().NotBeNull();
        var sinCuit = new RepositorioEnMemoria<ConfiguracionComercial>().Con(new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico });
        var sut = CrearServicio(configuraciones: sinCuit);
        AgregarComprobante(id: 1, idVenta: 1);

        // Act
        var resultado = await sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        resultado.MotivoUltimoError.Should().Be("La facturación no está configurada: falta el CUIT del comercio.");
        await _arca.DidNotReceiveWithAnyArgs().ObtenerUltimoAutorizadoAsync(default!, default, default, default);
    }

    [Fact]
    public async Task EmitirAsync_CancelacionDespuesDeReservar_PropagaYElNumeroQuedaGuardadoComoIncierto()
    {
        // Arrange
        var comprobante = AgregarComprobante(id: 1, idVenta: 1);
        using var cancelacion = new CancellationTokenSource();
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>()).Returns<Task<RespuestaCaeDto>>(_ =>
        {
            cancelacion.Cancel();
            throw new OperationCanceledException(cancelacion.Token);
        });

        // Act
        var accion = async () => await _sut.EmitirAsync(1, cancelacion.Token);

        // Assert: la reserva ya se había guardado (registro de intención)
        await accion.Should().ThrowAsync<OperationCanceledException>();
        _registro.Should().Contain("guardar");
        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        comprobante.NumeroComprobante.Should().Be(42);
        _unitOfWork.Received(1).DescartarCambios();
    }

    // ---------- Rechazado: se rearma con los datos actuales (FE-17) ----------

    [Fact]
    public async Task EmitirAsync_RechazadoConClienteQueCambioDeCondicion_SeRearmaConOtroTipoYElReceptorNuevo()
    {
        // Arrange: se emitió una Factura A al cliente 5 (Responsable Inscripto) y ARCA la rechazó
        var clienteAnterior = ClientesDePrueba.Crear(id: 5, razonSocialONombre: "Papelera Sur S.A.");
        var comprobante = AgregarComprobante(
            id: 1,
            idVenta: 1,
            idCliente: 5,
            tipo: TipoComprobanteFiscalEnum.FacturaA,
            receptor: ReceptorFiscal.Desde(clienteAnterior));
        comprobante.ReservarNumero(42, AhoraUtc());
        comprobante.Rechazar("Condición IVA del receptor inválida", AhoraUtc());

        // Se corrigió el cliente: ahora es consumidor final con DNI
        _clientes.Con(ClientesDePrueba.Crear(
            id: 5,
            razonSocialONombre: "Juan Pérez",
            tipoDocumento: TipoDocumentoEnum.Dni,
            numeroDocumento: "30123456",
            condicionIva: CondicionIvaEnum.ConsumidorFinal));

        // Act
        var resultado = await _sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        comprobante.Receptor.NumeroDocumento.Should().Be("30123456");
        var solicitud = _solicitudes.Should().ContainSingle().Subject;
        solicitud.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        solicitud.Receptor.TipoDocumento.Should().Be(TipoDocumentoEnum.Dni);
    }

    [Fact]
    public async Task EmitirAsync_RechazadoDeUnClienteDadoDeBaja_SeRearmaComoConsumidorFinalAnonimo()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 5, razonSocialONombre: "Papelera Sur S.A.");
        var comprobante = AgregarComprobante(
            id: 1,
            idVenta: 1,
            idCliente: 5,
            tipo: TipoComprobanteFiscalEnum.FacturaA,
            receptor: ReceptorFiscal.Desde(cliente));
        comprobante.ReservarNumero(42, AhoraUtc());
        comprobante.Rechazar("Rechazado", AhoraUtc());
        cliente.MarkAsDeleted();
        _clientes.Con(cliente);

        // Act
        await _sut.EmitirAsync(1);

        // Assert
        comprobante.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        comprobante.Receptor.EsAnonimo.Should().BeTrue();
    }

    [Fact]
    public async Task EmitirAsync_RechazadoSinCuitCargado_NoLoModificaNiGuarda()
    {
        // Arrange
        var sinCuit = new RepositorioEnMemoria<ConfiguracionComercial>().Con(new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico });
        var sut = CrearServicio(configuraciones: sinCuit);
        var comprobante = AgregarComprobante(id: 1, idVenta: 1);
        comprobante.ReservarNumero(42, AhoraUtc());
        comprobante.Rechazar("Rechazado", AhoraUtc());

        // Act
        var resultado = await sut.EmitirAsync(1);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    // ---------- Reintento en lote (FE-23, sección 8.3) ----------

    [Fact]
    public async Task ReintentarLoteAsync_ActorQueNoEsGerente_LanzaOperacionNoAutorizadaSinProcesar()
    {
        AgregarComprobante(id: 1, idVenta: 1);

        var accion = async () => await _sut.ReintentarLoteAsync(IdEncargado, [1]);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task ReintentarLoteAsync_ActorInexistente_LanzaOperacionNoAutorizada()
    {
        var accion = async () => await _sut.ReintentarLoteAsync(99, [1]);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task ReintentarLoteAsync_VariosTalonarios_ProcesaPorPuntoDeVentaYPorAntiguedad()
    {
        // Arrange: ids 1 (PV 2), 2 y 3 (PV 1)
        var c1 = AgregarComprobante(id: 1, idVenta: 1, puntoVenta: 2);
        var c2 = AgregarComprobante(id: 2, idVenta: 2, puntoVenta: 1);
        var c3 = AgregarComprobante(id: 3, idVenta: 3, puntoVenta: 1);

        // Act: se piden desordenados
        var resultado = await _sut.ReintentarLoteAsync(IdGerente, [3, 1, 2]);

        // Assert: el contador del talonario avanza en el orden de procesamiento
        c2.NumeroComprobante.Should().Be(42);
        c3.NumeroComprobante.Should().Be(43);
        c1.NumeroComprobante.Should().Be(44);
        resultado.TotalProcesados.Should().Be(3);
        resultado.TotalAutorizados.Should().Be(3);
        resultado.ComprobantesActualizados.Select(c => c.IdComprobante).Should().Equal(2, 3, 1);
    }

    [Fact]
    public async Task ReintentarLoteAsync_IncertoYPendienteDelMismoTalonario_ConciliaPrimeroElIncierto()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        AgregarIncierto(id: 2, idVenta: 2, numero: 41);
        _ultimoAutorizado = 41;
        ConsultaDevuelve(Existe(Total));

        // Act
        var resultado = await _sut.ReintentarLoteAsync(IdGerente, [1, 2]);

        // Assert
        _registro.Where(r => r.StartsWith("consultar", StringComparison.Ordinal) || r.StartsWith("enviar", StringComparison.Ordinal)).Should().Equal("consultar:1-41", "enviar:1-42");
        resultado.ComprobantesActualizados.Select(c => c.IdComprobante).Should().Equal(2, 1);
        resultado.TotalAutorizados.Should().Be(2);
    }

    [Fact]
    public async Task ReintentarLoteAsync_IgnoraLosComprobantesYaAutorizados()
    {
        // Arrange
        var autorizado = AgregarComprobante(id: 1, idVenta: 1);
        autorizado.ReservarNumero(40, AhoraUtc());
        autorizado.Autorizar(Cae, VencimientoCae, Hoy, AhoraUtc());
        AgregarComprobante(id: 2, idVenta: 2);

        // Act
        var resultado = await _sut.ReintentarLoteAsync(IdGerente, [1, 2]);

        // Assert
        resultado.TotalProcesados.Should().Be(1);
        resultado.ComprobantesActualizados.Should().ContainSingle().Which.IdComprobante.Should().Be(2);
    }

    [Fact]
    public async Task ReintentarLoteAsync_InformaElProgresoDespuesDeCadaComprobante()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        AgregarComprobante(id: 2, idVenta: 2);
        AgregarComprobante(id: 3, idVenta: 3);
        var progreso = new ProgresoDePrueba();

        // Act
        await _sut.ReintentarLoteAsync(IdGerente, [1, 2, 3], progreso);

        // Assert
        progreso.Valores.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task ReintentarLoteAsync_SeCancelaEntreComprobantes_LanzaYLosYaProcesadosQuedanGuardados()
    {
        // Arrange
        var c1 = AgregarComprobante(id: 1, idVenta: 1);
        var c2 = AgregarComprobante(id: 2, idVenta: 2);
        using var cancelacion = new CancellationTokenSource();
        var progreso = new ProgresoDePrueba(onReport: _ => cancelacion.Cancel());

        // Act
        var accion = async () => await _sut.ReintentarLoteAsync(IdGerente, [1, 2], progreso, cancelacion.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
        c1.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        c2.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
    }

    [Fact]
    public async Task ReintentarLoteAsync_UnaExcepcionDeDominioNoCortaElLote_ElComprobanteCuentaComoSinResolver()
    {
        // Arrange: el rechazado no se puede rearmar porque su venta ya no existe
        var roto = AgregarComprobante(id: 1, idVenta: 77, crearVenta: false);
        roto.ReservarNumero(40, AhoraUtc());
        roto.Rechazar("Rechazado", AhoraUtc());
        AgregarComprobante(id: 2, idVenta: 2);

        // Act
        var resultado = await _sut.ReintentarLoteAsync(IdGerente, [1, 2]);

        // Assert
        resultado.TotalProcesados.Should().Be(2);
        resultado.TotalSinResolver.Should().Be(1);
        resultado.TotalAutorizados.Should().Be(1);
        resultado.TotalRechazados.Should().Be(0);
        roto.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
    }

    [Fact]
    public async Task ReintentarLoteAsync_CuentaAutorizadosRechazadosYSinResolver()
    {
        // Arrange: la primera se autoriza, la segunda la rechaza ARCA y la tercera queda incierta
        AgregarComprobante(id: 1, idVenta: 1);
        AgregarComprobante(id: 2, idVenta: 2);
        AgregarComprobante(id: 3, idVenta: 3);
        var respuestas = new Queue<RespuestaCaeDto>(
        [
            Autorizado(42),
            Respuesta(ResultadoSolicitudFiscalEnum.Rechazado, "No"),
            Respuesta(ResultadoSolicitudFiscalEnum.Incierto, "Timeout")
        ]);
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(respuestas.Dequeue()));

        // Act
        var resultado = await _sut.ReintentarLoteAsync(IdGerente, [1, 2, 3]);

        // Assert
        resultado.TotalProcesados.Should().Be(3);
        resultado.TotalAutorizados.Should().Be(1);
        resultado.TotalRechazados.Should().Be(1);
        resultado.TotalSinResolver.Should().Be(1);
    }

    // ---------- Delegaciones ----------

    [Fact]
    public async Task ListarNoAutorizadosAsync_DelegaEnLaConsultaDeLaConsola()
    {
        var consulta = new ConsultaComprobantesFiscalesDto { Pagina = 2 };
        var pagina = new ComprobantesFiscalesPaginadosDto { TotalRegistros = 5, PaginaActual = 2, TamanoPagina = 20 };
        _consultas.ListarNoAutorizadosAsync(consulta, Arg.Any<CancellationToken>()).Returns(pagina);

        var resultado = await _sut.ListarNoAutorizadosAsync(consulta);

        resultado.Should().BeSameAs(pagina);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VerificarServicioAsync_DevuelveLaSaludInformadaPorArca(bool sano)
    {
        _arca.VerificarSaludAsync(Arg.Any<CancellationToken>()).Returns(sano);

        var resultado = await _sut.VerificarServicioAsync();

        resultado.Should().Be(sano);
    }

    // ---------- Ayudas ----------

    // ---------- FE-35: un resultado ya recibido de ARCA no se pierde por una cancelación ----------

    [Fact]
    public async Task EmitirAsync_SeCancelaTrasRecibirElCae_ElGuardadoDeLaAutorizacionRecibeUnTokenNoCancelado()
    {
        // Arrange: el presupuesto de tiempo vence justo después de que ARCA contesta con el CAE.
        var comprobante = AgregarComprobante(id: 1, idVenta: 1);
        using var cancelacion = new CancellationTokenSource();
        var tokensDeGuardado = new List<CancellationToken>();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(ci =>
        {
            tokensDeGuardado.Add(ci.Arg<CancellationToken>());
            return Task.FromResult(1);
        });
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            cancelacion.Cancel();
            return Task.FromResult(Autorizado(ci.Arg<SolicitudCaeDto>().Numero));
        });

        // Act
        var resultado = await _sut.EmitirAsync(1, cancelacion.Token);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        comprobante.Cae.Should().Be(Cae);
        tokensDeGuardado.Should().HaveCount(2);
        tokensDeGuardado[0].CanBeCanceled.Should().BeTrue("la reserva del número sí es cancelable");
        tokensDeGuardado[1].IsCancellationRequested.Should().BeFalse("el CAE recibido no puede perderse (FE-35)");
        tokensDeGuardado[1].CanBeCanceled.Should().BeFalse();
    }

    [Fact]
    public async Task EmitirAsync_SeCancelaTrasUnRechazo_ElGuardadoDelRechazoNoSeCancela()
    {
        // Arrange
        AgregarComprobante(id: 1, idVenta: 1);
        using var cancelacion = new CancellationTokenSource();
        var tokensDeGuardado = new List<CancellationToken>();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(ci =>
        {
            tokensDeGuardado.Add(ci.Arg<CancellationToken>());
            return Task.FromResult(1);
        });
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cancelacion.Cancel();
            return Task.FromResult(Respuesta(ResultadoSolicitudFiscalEnum.Rechazado, "CUIT inválido"));
        });

        // Act
        var resultado = await _sut.EmitirAsync(1, cancelacion.Token);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
        tokensDeGuardado.Last().CanBeCanceled.Should().BeFalse();
    }

    [Fact]
    public async Task ObtenerPorVentaAsync_VentaConComprobante_DevuelveSuEstadoActual()
    {
        // Arrange
        var comprobante = AgregarComprobante(id: 1, idVenta: 7);
        comprobante.ReservarNumero(40, AhoraUtc());

        // Act
        var resultado = await _sut.ObtenerPorVentaAsync(7);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        resultado.NumeroComprobante.Should().Be(40);
        _unitOfWork.Received(1).DescartarCambios();
    }

    [Fact]
    public async Task ObtenerPorVentaAsync_VentaSinComprobante_DevuelveNull()
    {
        var resultado = await _sut.ObtenerPorVentaAsync(99);

        resultado.Should().BeNull();
    }

    private FiscalService CrearServicio(RepositorioEnMemoria<ConfiguracionComercial> configuraciones)
    {
        return new FiscalService(
            _comprobantes,
            _ventas,
            _liquidaciones,
            _articulos,
            _clientes,
            configuraciones,
            _usuarios,
            _terminales,
            _consultas,
            _turnos,
            _terminalLocal,
            _arca,
            _bloqueo,
            _unitOfWork,
            new PresupuestoEmisionFiscal(TimeSpan.FromSeconds(12)),
            RelojDePrueba.EnQuinceDeOctubre());
    }

    private static ConfiguracionComercial ConfiguracionConCuit(CondicionFiscalEmisorEnum condicion)
    {
        var configuracion = new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico };
        configuracion.CambiarDatosFiscales(condicion, Cuit);
        return configuracion;
    }

    private static Usuario CrearUsuario(int id, RolUsuarioEnum rol)
    {
        var usuario = Usuario.Crear(
            $"usuario.{id}",
            "Nombre",
            "Apellido",
            "hash",
            rol,
            rol == RolUsuarioEnum.Gerente ? "gerente@example.com" : null);
        usuario.Id = id;
        return usuario;
    }

    private static DateTime AhoraUtc()
    {
        return new DateTime(2026, 10, 15, 15, 0, 0, DateTimeKind.Utc);
    }

    private Venta AgregarVenta(int id, params (int IdArticulo, int Cantidad, decimal Precio, TratamientoIvaEnum Tratamiento)[] renglones)
    {
        var venta = Venta.Registrar(idTurno: 1, idUsuario: 2, idCliente: null, idPresupuestoOrigen: null, idListaOrigen: null);
        venta.Id = id;
        foreach (var (idArticulo, cantidad, precio, tratamiento) in renglones)
        {
            venta.AgregarItem(idArticulo, cantidad, precio, costoUnitario: 0m, tratamiento);
        }

        _ventas.Con(venta);
        return venta;
    }

    private ComprobanteFiscal AgregarComprobante(
        int id,
        int idVenta,
        int puntoVenta = PuntoVenta,
        TipoComprobanteFiscalEnum tipo = TipoComprobanteFiscalEnum.FacturaB,
        ReceptorFiscal? receptor = null,
        int? idCliente = null,
        bool crearVenta = true)
    {
        if (crearVenta)
        {
            var venta = AgregarVenta(idVenta, (IdArticulo, 2, 1000m, TratamientoIvaEnum.Gravado21));
            if (idCliente is not null)
            {
                _ventas.Quitar(venta);
                var conCliente = Venta.Registrar(1, 2, idCliente, null, null);
                conCliente.Id = idVenta;
                conCliente.AgregarItem(IdArticulo, 2, 1000m, 0m, TratamientoIvaEnum.Gravado21);
                _ventas.Con(conCliente);
            }
        }

        var comprobante = ComprobanteFiscal.Crear(idVenta, tipo, puntoVenta, receptor ?? ReceptorFiscal.ConsumidorFinalAnonimo(), Total);
        comprobante.Id = id;
        _comprobantes.Con(comprobante);
        return comprobante;
    }

    private ComprobanteFiscal AgregarIncierto(int id, int idVenta, int numero, int puntoVenta = PuntoVenta)
    {
        var comprobante = AgregarComprobante(id, idVenta, puntoVenta);
        comprobante.ReservarNumero(numero, AhoraUtc());
        return comprobante;
    }

    private void ConsultaDevuelve(ResultadoConsultaComprobanteDto resultado)
    {
        _arca.ConsultarComprobanteAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TipoComprobanteFiscalEnum>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                _registro.Add($"consultar:{ci.ArgAt<int>(1)}-{ci.ArgAt<int>(3)}");
                return Task.FromResult(resultado);
            });
    }

    private static RespuestaCaeDto Autorizado(int numero)
    {
        return new RespuestaCaeDto
        {
            Resultado = ResultadoSolicitudFiscalEnum.Autorizado,
            Cae = Cae,
            FechaVtoCae = VencimientoCae,
            NumeroComprobante = numero
        };
    }

    private static RespuestaCaeDto Respuesta(ResultadoSolicitudFiscalEnum resultado, string motivo)
    {
        return new RespuestaCaeDto { Resultado = resultado, Motivo = motivo };
    }

    private static ResultadoConsultaComprobanteDto Indeterminado()
    {
        return new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.Indeterminado };
    }

    private static ResultadoConsultaComprobanteDto Existe(
        decimal importeTotal,
        DateOnly? fechaComprobante = null,
        TipoDocumentoEnum? tipoDocumento = null,
        string? numeroDocumento = null)
    {
        return new ResultadoConsultaComprobanteDto
        {
            Resultado = ResultadoConsultaComprobanteEnum.Existe,
            Cae = Cae,
            FechaVtoCae = VencimientoCae,
            FechaComprobante = fechaComprobante,
            ImporteTotal = importeTotal,
            TipoDocumentoReceptor = tipoDocumento,
            NumeroDocumentoReceptor = numeroDocumento
        };
    }

    /// <summary><see cref="Progress{T}"/> publica en otro hilo; este reporta en el acto y permite reaccionar al avance.</summary>
    private sealed class ProgresoDePrueba(Action<int>? onReport = null) : IProgress<int>
    {
        public List<int> Valores { get; } = [];

        public void Report(int value)
        {
            Valores.Add(value);
            onReport?.Invoke(value);
        }
    }

    // ---------- FacturarVentaAsync: facturación posterior (Módulo 5.5, VF-07 a VF-13) ----------

    private const int IdVentaPosterior = 50;
    private const int IdTurnoDeLaVenta = 1;
    private const int IdTurnoAbiertoLocal = 1;

    [Fact]
    public async Task FacturarVentaAsync_GerenteSobreVentaSinComprobante_CreaEmiteYDevuelveElComprobanteAutorizado()
    {
        // Arrange
        AgregarVentaSinComprobante();

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: null);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.Cae.Should().Be(Cae);
        resultado.IdVenta.Should().Be(IdVentaPosterior);
        resultado.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        _comprobantes.Entidades.Should().ContainSingle(c => c.IdVenta == IdVentaPosterior);
    }

    [Fact]
    public async Task FacturarVentaAsync_Emision_UsaLaFechaDelDiaDeLaEmision()
    {
        // Arrange: VF-11, aunque la venta sea de otro día la fecha del comprobante es la de hoy
        AgregarVentaSinComprobante();

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        _solicitudes.Should().ContainSingle().Which.FechaComprobante.Should().Be(Hoy);
        resultado!.FechaComprobante.Should().Be(Hoy);
    }

    [Fact]
    public async Task FacturarVentaAsync_VentaQueYaTieneComprobante_LanzaDomainExceptionSinLlamarAArca()
    {
        // Arrange
        AgregarVentaSinComprobante();
        AgregarComprobante(id: 9, idVenta: IdVentaPosterior, crearVenta: false);

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*ya tiene comprobante fiscal*");
        _comprobantes.Entidades.Should().ContainSingle();
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task FacturarVentaAsync_OtraTerminalGanaLaCarrera_TraduceElIndiceUnicoAlMismoMensaje()
    {
        // Arrange: la consulta previa no ve el comprobante, pero el guardado viola el índice único de IdVenta (R-1)
        AgregarVentaSinComprobante();
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new RestriccionDeUnicidadException());

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage($"*{IdVentaPosterior}*ya tiene comprobante fiscal*");
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task FacturarVentaAsync_VentaConTotalCero_LanzaDomainException()
    {
        // Arrange: FE-30
        var venta = Venta.Registrar(IdTurnoDeLaVenta, 2, null);
        venta.Id = IdVentaPosterior;
        _ventas.Con(venta);

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*no tiene importe*");
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_FacturacionInactiva_LanzaDomainException()
    {
        // Arrange: sin CUIT cargado (FE-31)
        var sinCuit = new RepositorioEnMemoria<ConfiguracionComercial>()
            .Con(new ConfiguracionComercial { Id = ConfiguracionComercial.IdUnico });
        var servicio = CrearServicio(sinCuit);
        AgregarVentaSinComprobante();

        // Act
        var accion = async () => await servicio.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*facturación no está activa*");
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_VentaInexistente_LanzaDomainException()
    {
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, 999, null);

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*No se encontró la venta 999*");
    }

    [Fact]
    public async Task FacturarVentaAsync_ActorInexistente_LanzaOperacionNoAutorizada()
    {
        AgregarVentaSinComprobante();

        var accion = async () => await _sut.FacturarVentaAsync(idActor: 99, IdVentaPosterior, null);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_CajeroSobreVentaDeOtroTurno_LoRechazaSinCrearNada()
    {
        // Arrange: el cajero tiene abierto el turno 99; la venta es del turno 1 (VF-13)
        AgregarVentaSinComprobante();
        TurnoAbiertoEnLaTerminalLocal(idTurno: 99);

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdCajero, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>().WithMessage("*turno abierto de esta terminal*");
        _comprobantes.Entidades.Should().BeEmpty();
        await _arca.DidNotReceiveWithAnyArgs().SolicitarCaeAsync(default!, default);
    }

    [Fact]
    public async Task FacturarVentaAsync_CajeroSinTurnoAbierto_LoRechaza()
    {
        AgregarVentaSinComprobante();
        _turnos.ObtenerAbiertoDeTerminalAsync(IdTerminalLocal, Arg.Any<CancellationToken>()).Returns((TurnoCajaDto?)null);

        var accion = async () => await _sut.FacturarVentaAsync(IdCajero, IdVentaPosterior, null);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task FacturarVentaAsync_CajeroEnUnaPcSinTerminalActivada_LoRechaza()
    {
        AgregarVentaSinComprobante();
        _terminalLocal.IdTerminal.Returns((int?)null);

        var accion = async () => await _sut.FacturarVentaAsync(IdCajero, IdVentaPosterior, null);

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task FacturarVentaAsync_CajeroSobreLaVentaDeSuTurnoAbierto_Factura()
    {
        // Arrange
        AgregarVentaSinComprobante();
        TurnoAbiertoEnLaTerminalLocal(IdTurnoAbiertoLocal);

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdCajero, IdVentaPosterior, null);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
    }

    [Fact]
    public async Task FacturarVentaAsync_GerenteSobreVentaDeOtroTurno_FacturaSinConsultarElTurno()
    {
        // Arrange
        var venta = AgregarVentaSinComprobante(idTurno: 77);

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        venta.IdTurno.Should().Be(77);
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        await _turnos.DidNotReceiveWithAnyArgs().ObtenerAbiertoDeTerminalAsync(default, default);
    }

    [Fact]
    public async Task FacturarVentaAsync_CambioDeReceptor_ElComprobanteLlevaElReceptorNuevoYLaVentaNoCambiaDeCliente()
    {
        // Arrange: la venta fue a Consumidor Final y el cliente vuelve a pedir la factura a su nombre (VF-08, VF-09)
        var venta = AgregarVentaSinComprobante(idCliente: null);
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.");

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: cliente.Id);

        // Assert
        var comprobante = _comprobantes.Entidades.Should().ContainSingle().Subject;
        comprobante.Receptor.NumeroDocumento.Should().Be(cliente.NumeroDocumento);
        comprobante.Receptor.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
        comprobante.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaA);
        resultado!.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaA);
        venta.IdCliente.Should().BeNull();
    }

    [Fact]
    public async Task FacturarVentaAsync_SinReceptorElegido_UsaElClienteDeLaVenta()
    {
        // Arrange
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.");
        AgregarVentaSinComprobante(idCliente: cliente.Id);

        // Act
        await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: null);

        // Assert
        _comprobantes.Entidades.Single().Receptor.NumeroDocumento.Should().Be(cliente.NumeroDocumento);
    }

    [Fact]
    public async Task FacturarVentaAsync_CuentaCorrienteConOtroReceptor_LoRechazaSinCrearNada()
    {
        // Arrange: VF-10, la deuda está en la cuenta del cliente de la venta
        var deudor = AgregarCliente(20, "Distribuidora Norte S.A.");
        var otro = AgregarCliente(21, "Papelera Sur S.R.L.");
        AgregarVentaSinComprobante(idCliente: deudor.Id, medio: MedioPagoEnum.CuentaCorriente);

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: otro.Id);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*cuenta corriente*");
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_CuentaCorrienteConElMismoClienteDeLaVenta_Factura()
    {
        // Arrange
        var deudor = AgregarCliente(20, "Distribuidora Norte S.A.");
        AgregarVentaSinComprobante(idCliente: deudor.Id, medio: MedioPagoEnum.CuentaCorriente);

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: deudor.Id);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        _comprobantes.Entidades.Single().Receptor.NumeroDocumento.Should().Be(deudor.NumeroDocumento);
    }

    [Fact]
    public async Task FacturarVentaAsync_TotalSobreElTopeSinReceptor_LanzaReceptorNoIdentificado()
    {
        // Arrange: FE-20, la venta de 2000 alcanza el tope de 1500 y no hay cliente
        _configuraciones.Entidades[0].CambiarTopeConsumidorFinalAnonimo(1500m);
        AgregarVentaSinComprobante();

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<ReceptorNoIdentificadoException>();
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_TotalSobreElTopeConReceptorElegido_Factura()
    {
        // Arrange: FE-20 se evalúa contra el receptor elegido, no contra el cliente de la venta (anónimo)
        _configuraciones.Entidades[0].CambiarTopeConsumidorFinalAnonimo(1500m);
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.");
        AgregarVentaSinComprobante();

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: cliente.Id);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
    }

    [Fact]
    public async Task FacturarVentaAsync_ReceptorInexistente_LanzaDomainException()
    {
        AgregarVentaSinComprobante();

        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, idClienteReceptor: 404);

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*404*");
    }

    [Fact]
    public async Task FacturarVentaAsync_Factura_UsaElPuntoDeVentaDeLaTerminalLocal()
    {
        // Arrange: VF-12, la venta pudo cobrarse en otra terminal; manda el punto de venta de esta PC
        AgregarVentaSinComprobante();

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        resultado!.PuntoVenta.Should().Be(PuntoVentaLocal);
        _comprobantes.Entidades.Single().PuntoVenta.Should().Be(PuntoVentaLocal);
        _solicitudes.Single().PuntoVenta.Should().Be(PuntoVentaLocal);
    }

    [Fact]
    public async Task FacturarVentaAsync_TerminalLocalSinPuntoDeVenta_LanzaTerminalSinPuntoVenta()
    {
        // Arrange
        _terminales.Quitar(_terminales.Entidades[0]).Con(CrearTerminal(IdTerminalLocal, puntoVenta: null));
        AgregarVentaSinComprobante();

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<TerminalSinPuntoVentaException>();
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_PcSinTerminalActivada_LanzaDomainException()
    {
        AgregarVentaSinComprobante();
        _terminalLocal.IdTerminal.Returns((int?)null);

        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*no está activada como terminal*");
        _comprobantes.Entidades.Should().BeEmpty();
    }

    [Fact]
    public async Task FacturarVentaAsync_LaEmisionLanza_NoPropagaYDevuelveElComprobantePendiente()
    {
        // Arrange: FE-35 y RF-17, ninguna falla de la emisión se propaga; el comprobante queda para la Consola Fiscal
        AgregarVentaSinComprobante();
        _arca.ObtenerUltimoAutorizadoAsync(
                Arg.Any<string>(),
                Arg.Any<int>(),
                Arg.Any<TipoComprobanteFiscalEnum>(),
                Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Falla inesperada"));

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        resultado.Should().NotBeNull();
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        resultado.IdVenta.Should().Be(IdVentaPosterior);
        _comprobantes.Entidades.Should().ContainSingle();
    }

    [Fact]
    public async Task FacturarVentaAsync_ArcaRechaza_DevuelveElComprobanteRechazadoSinLanzar()
    {
        // Arrange
        AgregarVentaSinComprobante();
        _arca.SolicitarCaeAsync(Arg.Any<SolicitudCaeDto>(), Arg.Any<CancellationToken>())
            .Returns(Respuesta(ResultadoSolicitudFiscalEnum.Rechazado, "Rechazado por ARCA"));

        // Act
        var resultado = await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        resultado!.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
    }

    // ---------- ObtenerFacturaPdfAsync (Módulo 5.5, VF-14 a VF-17) ----------

    private static readonly DateOnly InicioActividades = new(2018, 3, 1);

    private void CompletarDatosDelEmisor()
    {
        _configuraciones.Entidades[0].CambiarDatosEmisor(
            "Librería Central S.R.L.",
            "Av. Corrientes 1234, CABA",
            "901-123456-7",
            InicioActividades,
            Hoy);
    }

    private ComprobanteFiscal AgregarComprobanteAutorizado(
        int idVenta,
        TipoComprobanteFiscalEnum tipo,
        ReceptorFiscal receptor)
    {
        var comprobante = ComprobanteFiscal.Crear(idVenta, tipo, PuntoVentaLocal, receptor, Total);
        comprobante.Id = 100 + idVenta;
        comprobante.ReservarNumero(42, AhoraUtc());
        comprobante.Autorizar(Cae, VencimientoCae, Hoy, AhoraUtc());
        _comprobantes.Con(comprobante);
        return comprobante;
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_ComprobanteNoAutorizado_LanzaDomainException()
    {
        // Arrange
        CompletarDatosDelEmisor();
        AgregarVentaSinComprobante();
        _comprobantes.Con(ComprobanteFiscal.Crear(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaB, 1, ReceptorFiscal.ConsumidorFinalAnonimo(), Total));

        // Act
        var accion = async () => await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*no tiene una factura autorizada*");
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_VentaSinComprobante_LanzaDomainException()
    {
        CompletarDatosDelEmisor();
        AgregarVentaSinComprobante();

        var accion = async () => await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*no tiene una factura autorizada*");
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_SinDatosDelEmisor_PideCompletarlosEnAjustes()
    {
        // Arrange: VF-15
        AgregarVentaSinComprobante();
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaB, ReceptorFiscal.ConsumidorFinalAnonimo());

        // Act
        var accion = async () => await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert
        await accion.Should().ThrowAsync<DomainException>()
            .WithMessage("Complete los datos del emisor en Ajustes para descargar la factura.");
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_CajeroSobreVentaDeOtroTurno_LoRechaza()
    {
        // Arrange
        CompletarDatosDelEmisor();
        AgregarVentaSinComprobante();
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaB, ReceptorFiscal.ConsumidorFinalAnonimo());
        TurnoAbiertoEnLaTerminalLocal(idTurno: 99);

        // Act
        var accion = async () => await _sut.ObtenerFacturaPdfAsync(IdCajero, IdVentaPosterior);

        // Assert
        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_CajeroSobreLaVentaDeSuTurno_ArmaLaFactura()
    {
        // Arrange
        CompletarDatosDelEmisor();
        AgregarVentaSinComprobante();
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaB, ReceptorFiscal.ConsumidorFinalAnonimo());
        TurnoAbiertoEnLaTerminalLocal(IdTurnoAbiertoLocal);

        // Act
        var factura = await _sut.ObtenerFacturaPdfAsync(IdCajero, IdVentaPosterior);

        // Assert
        factura.Comprobante.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_FacturaA_DiscriminaElIvaConElMismoDesgloseDelTicket()
    {
        // Arrange
        CompletarDatosDelEmisor();
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.", domicilio: "Calle Falsa 123");
        AgregarVentaSinComprobante(idCliente: cliente.Id);
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaA, ReceptorFiscal.Desde(cliente));

        // Act
        var factura = await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert: emisor
        factura.Emisor.RazonSocial.Should().Be("Librería Central S.R.L.");
        factura.Emisor.DomicilioComercial.Should().Be("Av. Corrientes 1234, CABA");
        factura.Emisor.IngresosBrutos.Should().Be("901-123456-7");
        factura.Emisor.InicioActividades.Should().Be(InicioActividades);
        factura.Emisor.Cuit.Should().Be(Cuit);

        // Assert: comprobante y receptor
        factura.Comprobante.Cae.Should().Be(Cae);
        factura.Comprobante.FechaVtoCae.Should().Be(VencimientoCae);
        factura.Comprobante.NumeroFormateado.Should().Be($"{PuntoVentaLocal:D5}-00000042");
        factura.Receptor.Nombre.Should().Be("Distribuidora Norte S.A.");
        factura.Receptor.DomicilioFiscal.Should().Be("Calle Falsa 123");
        factura.Receptor.NumeroDocumento.Should().Be(cliente.NumeroDocumento);
        factura.CondicionVenta.Should().Be(CondicionVentaFacturaEnum.Contado);

        // Assert: renglones (21 %: 2 x 1000 con IVA, neto 826,45 cada uno)
        var renglon = factura.Renglones.Should().ContainSingle().Subject;
        renglon.Descripcion.Should().Be("Cuaderno");
        renglon.Cantidad.Should().Be(2);
        renglon.PrecioUnitario.Should().Be(1000m);
        renglon.Importe.Should().Be(2000m);
        renglon.AlicuotaPorcentaje.Should().Be(21m);
        renglon.PrecioUnitarioSinIva.Should().Be(826.45m);
        renglon.ImporteSinIva.Should().Be(1652.89m);

        // Assert: desglose (neto + IVA = total)
        factura.Subtotal.Should().Be(2000m);
        factura.Descuento.Should().Be(0m);
        factura.Total.Should().Be(2000m);
        factura.ImporteNetoGravado.Should().Be(1652.89m);
        factura.ImporteIva.Should().Be(347.11m);
        factura.ImporteExento.Should().Be(0m);
        var alicuota = factura.Alicuotas.Should().ContainSingle().Subject;
        alicuota.AlicuotaPorcentaje.Should().Be(21m);
        alicuota.ImporteNetoGravado.Should().Be(1652.89m);
        alicuota.ImporteIva.Should().Be(347.11m);

        // Assert: datos crudos para el QR
        factura.DatosQr.CuitEmisor.Should().Be(Cuit);
        factura.DatosQr.ReceptorNumeroDocumento.Should().Be(cliente.NumeroDocumento);
        factura.DatosQr.Comprobante.Cae.Should().Be(Cae);
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_FacturaAConDescuentoYExento_RepartaElDescuentoComoElTicket()
    {
        // Arrange: un renglón gravado y uno exento, con descuento
        CompletarDatosDelEmisor();
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.");
        var venta = Venta.Registrar(IdTurnoDeLaVenta, 2, cliente.Id);
        venta.Id = IdVentaPosterior;
        venta.AgregarItem(IdArticulo, 1, 1210m, 0m, TratamientoIvaEnum.Gravado21);
        venta.AgregarItem(IdArticulo + 1, 1, 1000m, 0m, TratamientoIvaEnum.Exento);
        venta.AplicarDescuento(DescuentoComercial.Crear(TipoDescuentoEnum.Monto, 210m));
        venta.ImputarPago(MedioPagoEnum.Efectivo, venta.Total);
        _ventas.Con(venta);
        _articulos.Con(new Articulo { Id = IdArticulo + 1, Descripcion = "Libro", PrecioVenta = 1000m });
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaA, ReceptorFiscal.Desde(cliente));

        // Act
        var factura = await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert
        var esperado = DesgloseIva.Calcular(
            [
                new RenglonGravable(TratamientoIvaEnum.Gravado21, 1210m),
                new RenglonGravable(TratamientoIvaEnum.Exento, 1000m)
            ],
            210m,
            TipoComprobanteFiscalEnum.FacturaA);
        factura.Subtotal.Should().Be(2210m);
        factura.Descuento.Should().Be(210m);
        factura.Total.Should().Be(2000m);
        factura.ImporteNetoGravado.Should().Be(esperado.ImporteNetoGravado);
        factura.ImporteIva.Should().Be(esperado.ImporteIva);
        factura.ImporteExento.Should().Be(esperado.ImporteExento);
        (factura.ImporteNetoGravado + factura.ImporteIva + factura.ImporteExento).Should().Be(factura.Total);
        factura.Renglones.Should().Contain(r => r.TratamientoIva == TratamientoIvaEnum.Exento && r.AlicuotaPorcentaje == 0m);
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_FacturaC_NoDiscriminaIva()
    {
        // Arrange: emisor monotributista
        var monotributo = new RepositorioEnMemoria<ConfiguracionComercial>()
            .Con(ConfiguracionConCuit(CondicionFiscalEmisorEnum.Monotributo));
        monotributo.Entidades[0].CambiarDatosEmisor("Kiosco Uno", "Calle 1", "123", InicioActividades, Hoy);
        var servicio = CrearServicio(monotributo);
        AgregarVentaSinComprobante();
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaC, ReceptorFiscal.ConsumidorFinalAnonimo());

        // Act
        var factura = await servicio.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert
        factura.Alicuotas.Should().BeEmpty();
        factura.ImporteIva.Should().Be(0m);
        factura.Total.Should().Be(2000m);
        var renglon = factura.Renglones.Single();
        renglon.AlicuotaPorcentaje.Should().Be(0m);
        renglon.PrecioUnitarioSinIva.Should().Be(1000m);
        factura.Receptor.Nombre.Should().Be("Consumidor Final");
        factura.Receptor.NumeroDocumento.Should().BeNull();
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_VentaConPagoEnCuentaCorriente_ImprimeCondicionCuentaCorriente()
    {
        // Arrange
        CompletarDatosDelEmisor();
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.");
        AgregarVentaSinComprobante(idCliente: cliente.Id, medio: MedioPagoEnum.CuentaCorriente);
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaA, ReceptorFiscal.Desde(cliente));

        // Act
        var factura = await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert
        factura.CondicionVenta.Should().Be(CondicionVentaFacturaEnum.CuentaCorriente);
    }

    [Fact]
    public async Task ObtenerFacturaPdfAsync_FacturaEmitidaAOtroClienteQueElDeLaVenta_MuestraAlReceptorDelComprobante()
    {
        // Arrange: VF-08 y VF-09, la venta es de Consumidor Final y la factura salió a un cliente
        CompletarDatosDelEmisor();
        var cliente = AgregarCliente(20, "Distribuidora Norte S.A.");
        AgregarVentaSinComprobante(idCliente: null);
        AgregarComprobanteAutorizado(IdVentaPosterior, TipoComprobanteFiscalEnum.FacturaA, ReceptorFiscal.Desde(cliente));

        // Act
        var factura = await _sut.ObtenerFacturaPdfAsync(IdGerente, IdVentaPosterior);

        // Assert
        factura.Receptor.Nombre.Should().Be("Distribuidora Norte S.A.");
        factura.Receptor.NumeroDocumento.Should().Be(cliente.NumeroDocumento);
    }

    // ---------- Factura única de una liquidación de cuenta corriente (RF-39) ----------

    private const int IdLiquidacion = 8;

    [Fact]
    public async Task FacturarLiquidacionAsync_VariasVentas_EmiteUnaSolaFacturaConFechaDeHoyYElTotalLiquidado()
    {
        // Arrange
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Actualizado, Pendiente(1, 1000m, 1210m), Pendiente(2, 500m, 605m));

        // Act
        var resultado = await _sut.FacturarLiquidacionAsync(IdGerente, IdLiquidacion);

        // Assert
        resultado.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        resultado.IdLiquidacion.Should().Be(IdLiquidacion);
        resultado.IdVenta.Should().BeNull();
        var solicitud = _solicitudes.Should().ContainSingle().Subject;
        solicitud.FechaComprobante.Should().Be(Hoy);
        solicitud.Desglose.ImporteTotal.Should().Be(1815m);
        solicitud.Desglose.ImporteNetoGravado.Should().Be(1500m);
        solicitud.Desglose.ImporteIva.Should().Be(315m);
        _comprobantes.Entidades.Should().ContainSingle();
    }

    [Fact]
    public async Task FacturarLiquidacionAsync_VentaSoloCobro_QuedaFueraDelImporteFacturado()
    {
        // Arrange
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Original, Pendiente(1, 1210m, 1500m), Pendiente(2, 700m, 900m, tieneComprobante: true));

        // Act
        await _sut.FacturarLiquidacionAsync(IdGerente, IdLiquidacion);

        // Assert
        _solicitudes.Should().ContainSingle().Which.Desglose.ImporteTotal.Should().Be(1210m);
    }

    [Fact]
    public async Task FacturarLiquidacionAsync_TodasSoloCobro_LanzaDomainException()
    {
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Original, Pendiente(1, 700m, 900m, tieneComprobante: true));

        var accion = async () => await _sut.FacturarLiquidacionAsync(IdGerente, IdLiquidacion);

        await accion.Should().ThrowAsync<DomainException>().WithMessage("*no tiene ventas para facturar*");
    }

    [Fact]
    public async Task FacturarLiquidacionAsync_YaFacturada_LanzaDomainExceptionSinLlamarAArca()
    {
        // Arrange
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Original, Pendiente(1, 1000m, 1000m));
        await _sut.FacturarLiquidacionAsync(IdGerente, IdLiquidacion);

        // Act
        var accion = async () => await _sut.FacturarLiquidacionAsync(IdGerente, IdLiquidacion);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*ya tiene comprobante fiscal*");
        _solicitudes.Should().ContainSingle();
    }

    [Fact]
    public async Task ReintentarAsync_FacturaDeLiquidacionPendiente_RearmaElPedidoConSusRenglones()
    {
        // Arrange: la primera vez ARCA no contesta
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Actualizado, Pendiente(1, 1000m, 1210m), Pendiente(2, 100m, 200m, iva: TratamientoIvaEnum.Exento));
        var comprobante = ComprobanteFiscal.CrearParaLiquidacion(
            IdLiquidacion, TipoComprobanteFiscalEnum.FacturaA, PuntoVenta, ReceptorFiscal.Desde(_clientes.Entidades[0]), 1410m);
        comprobante.Id = 70;
        _comprobantes.Con(comprobante);

        // Act
        await _sut.ReintentarLoteAsync(IdGerente, [70]);

        // Assert
        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        var solicitud = _solicitudes.Should().ContainSingle().Subject;
        solicitud.Desglose.ImporteNetoGravado.Should().Be(1000m);
        solicitud.Desglose.ImporteIva.Should().Be(210m);
        solicitud.Desglose.ImporteExento.Should().Be(200m);
    }

    [Fact]
    public async Task ObtenerFacturaPdfDeLiquidacionAsync_FacturaA_LlevaLosRenglonesDeTodasLasVentas()
    {
        // Arrange: el mismo artículo al mismo precio en dos ventas sale en un renglón
        CompletarDatosDelEmisor();
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Actualizado, Pendiente(1, 1000m, 1210m), Pendiente(2, 900m, 1210m));
        await _sut.FacturarLiquidacionAsync(IdGerente, IdLiquidacion);

        // Act
        var factura = await _sut.ObtenerFacturaPdfDeLiquidacionAsync(IdGerente, IdLiquidacion);

        // Assert
        factura.CondicionVenta.Should().Be(CondicionVentaFacturaEnum.CuentaCorriente);
        factura.Total.Should().Be(2420m);
        factura.ImporteNetoGravado.Should().Be(2000m);
        factura.ImporteIva.Should().Be(420m);
        var renglon = factura.Renglones.Should().ContainSingle().Subject;
        renglon.Descripcion.Should().Be("Artículo liquidado");
        renglon.Cantidad.Should().Be(2);
    }

    [Fact]
    public async Task FacturarVentaAsync_VentaIncluidaEnUnaLiquidacion_LoRechazaTomandoElBloqueoDeLaCuenta()
    {
        // Arrange
        AgregarLiquidacion(ModoPrecioLiquidacionEnum.Original, Pendiente(IdVentaPosterior, 2000m, 2000m));
        AgregarVentaSinComprobante(idCliente: IdClienteLiquidado, medio: MedioPagoEnum.CuentaCorriente);

        // Act
        var accion = async () => await _sut.FacturarVentaAsync(IdGerente, IdVentaPosterior, null);

        // Assert
        await accion.Should().ThrowAsync<DomainException>().WithMessage("*liquidación*");
        await _bloqueo.Received(1).AdquirirAsync(IdClienteLiquidado, Arg.Any<CancellationToken>());
        _comprobantes.Entidades.Should().BeEmpty();
    }

    private const int IdClienteLiquidado = 20;

    private static VentaALiquidar Pendiente(
        int idVenta, decimal original, decimal hoy, bool tieneComprobante = false, TratamientoIvaEnum iva = TratamientoIvaEnum.Gravado21)
    {
        var articulo = new ArticuloALiquidar(IdArticulo, "Artículo liquidado", 1, original, null, original, hoy, iva);
        return new VentaALiquidar(idVenta, AhoraUtc(), original, original, null, 0m, tieneComprobante, [articulo]);
    }

    private void AgregarLiquidacion(ModoPrecioLiquidacionEnum modo, params VentaALiquidar[] ventas)
    {
        AgregarCliente(IdClienteLiquidado, "Distribuidora Norte S.A.");
        var liquidacion = LiquidacionCuentaCorriente.Registrar(IdClienteLiquidado, IdTurnoDeLaVenta, 2, modo, ventas, 0m, AhoraUtc());
        liquidacion.Id = IdLiquidacion;
        _liquidaciones.Con(liquidacion);
    }

    // ---------- Ayudas de la facturación posterior ----------

    private Venta AgregarVentaSinComprobante(
        int? idCliente = null,
        int idTurno = IdTurnoDeLaVenta,
        MedioPagoEnum medio = MedioPagoEnum.Efectivo)
    {
        var venta = Venta.Registrar(idTurno, 2, idCliente);
        venta.Id = IdVentaPosterior;
        venta.AgregarItem(IdArticulo, 2, 1000m, costoUnitario: 0m, TratamientoIvaEnum.Gravado21);
        venta.ImputarPago(medio, venta.Total);
        _ventas.Con(venta);
        return venta;
    }

    private Cliente AgregarCliente(int id, string nombre, string? domicilio = null)
    {
        var cliente = Cliente.Crear(
            nombre,
            TipoDocumentoEnum.Cuit,
            ClientesDePrueba.SiguienteCuit(),
            CondicionIvaEnum.ResponsableInscripto,
            domicilioFiscal: domicilio);
        cliente.Id = id;
        _clientes.Con(cliente);
        return cliente;
    }

    private void TurnoAbiertoEnLaTerminalLocal(int idTurno)
    {
        _turnos.ObtenerAbiertoDeTerminalAsync(IdTerminalLocal, Arg.Any<CancellationToken>()).Returns(new TurnoCajaDto
        {
            IdTurno = idTurno,
            IdUsuario = IdCajero,
            FechaApertura = AhoraUtc(),
            SaldoInicial = 0m,
            Estado = EstadoTurnoEnum.Abierto
        });
    }

    private static Terminal CrearTerminal(int id, int? puntoVenta)
    {
        var terminal = Terminal.Crear("Mostrador 2", "PC-2");
        terminal.Id = id;
        if (puntoVenta is int pv)
        {
            terminal.AsignarPuntoVenta(pv);
        }

        return terminal;
    }
}
