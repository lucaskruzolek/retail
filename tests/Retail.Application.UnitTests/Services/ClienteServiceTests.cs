using System.Linq.Expressions;
using FluentAssertions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Retail.Application.DTOs.Clientes;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Application.Validators.Clientes;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

public class ClienteServiceTests
{
    private readonly IRepository<Cliente> _clienteRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly CrearClienteValidator _crearValidator;
    private readonly ActualizarClienteValidator _actualizarValidator;
    private readonly RegistrarCobranzaValidator _cobranzaValidator;
    private readonly Retail.Application.Interfaces.Services.ICajaService _cajaService;
    private readonly Retail.Application.Interfaces.Infrastructure.ITicketPrinterService _ticketPrinterService;
    private readonly ClienteService _sut;

    public ClienteServiceTests()
    {
        _clienteRepository = Substitute.For<IRepository<Cliente>>();
        _unitOfWork = Substitute.For<IUnitOfWork>();
        _crearValidator = new CrearClienteValidator();
        _actualizarValidator = new ActualizarClienteValidator();
        _cobranzaValidator = new RegistrarCobranzaValidator();
        _cajaService = Substitute.For<Retail.Application.Interfaces.Services.ICajaService>();
        _ticketPrinterService = Substitute.For<Retail.Application.Interfaces.Infrastructure.ITicketPrinterService>();

        _sut = new ClienteService(
            _clienteRepository,
            _unitOfWork,
            _crearValidator,
            _actualizarValidator,
            _cobranzaValidator,
            _cajaService,
            _ticketPrinterService);
    }

#pragma warning disable CA1861
    public static TheoryData<FiltroDeudaClienteEnum[]?, FiltroCuentaCorrienteClienteEnum[]?, string[]> CasosFiltroDeudaYCuentaCorriente =>
        new()
        {
            { new[] { FiltroDeudaClienteEnum.ConDeuda }, null, new[] { "Con deuda" } },
            { new[] { FiltroDeudaClienteEnum.SinDeuda }, null, new[] { "Habilitado sin deuda", "Sin cuenta" } },
            { new[] { FiltroDeudaClienteEnum.ConDeuda, FiltroDeudaClienteEnum.SinDeuda }, null, new[] { "Con deuda", "Habilitado sin deuda", "Sin cuenta" } },
            { null, new[] { FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente }, new[] { "Con deuda", "Habilitado sin deuda" } },
            { null, new[] { FiltroCuentaCorrienteClienteEnum.SinCuentaCorriente }, new[] { "Sin cuenta" } },
            { new[] { FiltroDeudaClienteEnum.SinDeuda }, new[] { FiltroCuentaCorrienteClienteEnum.ConCuentaCorriente }, new[] { "Habilitado sin deuda" } },
            { new[] { FiltroDeudaClienteEnum.ConDeuda }, new[] { FiltroCuentaCorrienteClienteEnum.SinCuentaCorriente }, Array.Empty<string>() }
        };

#pragma warning restore CA1861
    [Theory]
    [MemberData(nameof(CasosFiltroDeudaYCuentaCorriente))]
    public async Task ListarClientesPaginadosAsync_ConEstadosDeDeudaYCuentaCorriente_FiltraPorCombinacion(
        FiltroDeudaClienteEnum[]? estadosDeuda,
        FiltroCuentaCorrienteClienteEnum[]? estadosCuentaCorriente,
        string[] esperados)
    {
        // Arrange
        var clientes = new List<Cliente>
        {
            ClientesDePrueba.Crear(id: 1, razonSocialONombre: "Con deuda", numeroDocumento: "30111111118", tieneCuentaCorriente: true, limiteCredito: 50000m, saldoCuentaCorriente: 15000m),
            ClientesDePrueba.Crear(id: 2, razonSocialONombre: "Habilitado sin deuda", numeroDocumento: "30222222229", tieneCuentaCorriente: true, limiteCredito: 20000m),
            ClientesDePrueba.Crear(id: 3, razonSocialONombre: "Sin cuenta", numeroDocumento: "30333333305")
        };
        _clienteRepository.ListAllAsync(false, Arg.Any<CancellationToken>()).Returns(clientes);

        var consulta = new ConsultaClientesDto
        {
            EstadosDeuda = estadosDeuda ?? [],
            EstadosCuentaCorriente = estadosCuentaCorriente ?? [],
            TamanoPagina = 50
        };

        // Act
        var resultado = await _sut.ListarClientesPaginadosAsync(consulta);

        // Assert
        resultado.Items.Select(c => c.RazonSocialONombre).Should().BeEquivalentTo(esperados);
        resultado.TotalRegistros.Should().Be(esperados.Length);
    }

    [Fact]
    public async Task BuscarClientesAsync_TerminoVacio_RetornaTodosOrdenadosPorNombre()
    {
        // Arrange
        var clientes = new List<Cliente>
        {
            ClientesDePrueba.Crear(id: 1, razonSocialONombre: "Zeta Librería", numeroDocumento: "30111111118", tipoDocumento: TipoDocumentoEnum.Cuit),
            ClientesDePrueba.Crear(id: 2, razonSocialONombre: "Alfa Papelería", numeroDocumento: "30222222229", tipoDocumento: TipoDocumentoEnum.Cuit)
        };

        _clienteRepository.ListAllAsync(false, Arg.Any<CancellationToken>())
            .Returns(clientes);

        // Act
        var result = await _sut.BuscarClientesAsync("");

        // Assert
        result.Should().HaveCount(2);
        result[0].RazonSocialONombre.Should().Be("Alfa Papelería");
        result[1].RazonSocialONombre.Should().Be("Zeta Librería");
    }

    [Fact]
    public async Task BuscarClientesAsync_FiltroPorDocumentoONombre_RetornaFiltrados()
    {
        // Arrange
        var clientes = new List<Cliente>
        {
            ClientesDePrueba.Crear(id: 1, razonSocialONombre: "Librería Central", numeroDocumento: "30111111118", tipoDocumento: TipoDocumentoEnum.Cuit),
            ClientesDePrueba.Crear(id: 2, razonSocialONombre: "Papelería Sur", numeroDocumento: "30999999995", tipoDocumento: TipoDocumentoEnum.Cuit)
        };

        _clienteRepository.ListAllAsync(false, Arg.Any<CancellationToken>())
            .Returns(clientes);

        // Act
        var result = await _sut.BuscarClientesAsync("9999");

        // Assert
        result.Should().ContainSingle(c => c.RazonSocialONombre == "Papelería Sur");
    }

    [Fact]
    public async Task ObtenerClientePorIdAsync_ClienteExiste_RetornaDto()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 5, razonSocialONombre: "Cliente Uno", numeroDocumento: "30123456781", tieneCuentaCorriente: true, limiteCredito: 20000m, saldoCuentaCorriente: 5000m, tipoDocumento: TipoDocumentoEnum.Cuit);

        _clienteRepository.GetByIdAsync(5, Arg.Any<CancellationToken>())
            .Returns(cliente);

        // Act
        var result = await _sut.ObtenerClientePorIdAsync(5);

        // Assert
        result.Should().NotBeNull();
        result!.IdCliente.Should().Be(5);
        result.CreditoDisponible.Should().Be(15000m);
    }

    [Fact]
    public async Task ObtenerClientePorIdAsync_ClienteNoExiste_RetornaNull()
    {
        // Arrange
        _clienteRepository.GetByIdAsync(99, Arg.Any<CancellationToken>())
            .Returns((Cliente?)null);

        // Act
        var result = await _sut.ObtenerClientePorIdAsync(99);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task CrearClienteAsync_DatosValidos_AgregaPersisteYRetornaDto()
    {
        // Arrange
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "Distribuidora Norte",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-33445566-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = true,
            LimiteCredito = 60000m
        };

        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());

        // Act
        var result = await _sut.CrearClienteAsync(dto);

        // Assert
        result.Should().NotBeNull();
        result.RazonSocialONombre.Should().Be("Distribuidora Norte");
        result.LimiteCredito.Should().Be(60000m);
        await _clienteRepository.Received(1).AddAsync(Arg.Any<Cliente>(), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearClienteAsync_SinDocumento_NoBuscaDuplicadosYLoGuarda()
    {
        // Arrange: varios clientes pueden no tener documento, así que no hay nada que comparar.
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "Ana Pérez",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal
        };

        // Act
        var result = await _sut.CrearClienteAsync(dto);

        // Assert
        result.TipoDocumento.Should().BeNull();
        result.NumeroDocumento.Should().BeNull();
        result.TextoDocumento.Should().Be("Sin documento");
        await _clienteRepository.DidNotReceive().FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>());
        await _clienteRepository.Received(1).AddAsync(Arg.Any<Cliente>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CrearClienteAsync_DocumentoDuplicado_LanzaInvalidOperationException()
    {
        // Arrange
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "Distribuidora Norte",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-33445566-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto
        };

        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente> { ClientesDePrueba.Crear(id: 1, numeroDocumento: "30334455668", tipoDocumento: TipoDocumentoEnum.Cuit) });

        // Act
        var act = async () => await _sut.CrearClienteAsync(dto);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Ya existe un cliente activo*");
        await _clienteRepository.DidNotReceive().AddAsync(Arg.Any<Cliente>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarClienteAsync_DatosValidos_ActualizaYPersiste()
    {
        // Arrange
        var clienteExistente = ClientesDePrueba.Crear(id: 3, razonSocialONombre: "Nombre Original", numeroDocumento: "30111111118", tieneCuentaCorriente: false, limiteCredito: 0m, tipoDocumento: TipoDocumentoEnum.Cuit);

        var dto = new ActualizarClienteDto
        {
            IdCliente = 3,
            RazonSocialONombre = "Nombre Modificado",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-11111111-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = true,
            LimiteCredito = 25000m
        };

        _clienteRepository.GetByIdAsync(3, Arg.Any<CancellationToken>())
            .Returns(clienteExistente);

        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());

        // Act
        await _sut.ActualizarClienteAsync(dto);

        // Assert
        clienteExistente.RazonSocialONombre.Should().Be("Nombre Modificado");
        clienteExistente.TieneCuentaCorriente.Should().BeTrue();
        clienteExistente.LimiteCredito.Should().Be(25000m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarClienteAsync_ClienteInexistente_LanzaKeyNotFoundException()
    {
        // Arrange
        var dto = new ActualizarClienteDto
        {
            IdCliente = 99,
            RazonSocialONombre = "No Existe",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "12345678",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m
        };

        _clienteRepository.GetByIdAsync(99, Arg.Any<CancellationToken>())
            .Returns((Cliente?)null);

        // Act
        var act = async () => await _sut.ActualizarClienteAsync(dto);

        // Assert
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task ActualizarClienteAsync_DocumentoColisionaConOtroCliente_LanzaInvalidOperationException()
    {
        // Arrange
        var clienteExistente = ClientesDePrueba.Crear(id: 3, razonSocialONombre: "Cliente Tres", numeroDocumento: "30111111118", tipoDocumento: TipoDocumentoEnum.Cuit);

        var dto = new ActualizarClienteDto
        {
            IdCliente = 3,
            RazonSocialONombre = "Cliente Tres",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-22222222-9",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m
        };

        _clienteRepository.GetByIdAsync(3, Arg.Any<CancellationToken>())
            .Returns(clienteExistente);

        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente> { ClientesDePrueba.Crear(id: 4, numeroDocumento: "30222222229", tipoDocumento: TipoDocumentoEnum.Cuit) });

        // Act
        var act = async () => await _sut.ActualizarClienteAsync(dto);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Ya existe otro cliente activo*");
    }

    [Fact]
    public async Task ActualizarClienteAsync_LimiteMenorALaDeuda_DescartaLosCambiosYNoGuarda()
    {
        // Arrange: el nombre se modifica antes de que el Dominio rechace el nuevo límite
        var clienteExistente = ClientesDePrueba.Crear(id: 3, razonSocialONombre: "Nombre Original", numeroDocumento: "30111111118", tieneCuentaCorriente: true, limiteCredito: 50000m, saldoCuentaCorriente: 20000m, tipoDocumento: TipoDocumentoEnum.Cuit);

        var dto = new ActualizarClienteDto
        {
            IdCliente = 3,
            RazonSocialONombre = "Nombre Modificado",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-11111111-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = true,
            LimiteCredito = 100m
        };

        _clienteRepository.GetByIdAsync(3, Arg.Any<CancellationToken>())
            .Returns(clienteExistente);

        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());

        // Act
        var act = async () => await _sut.ActualizarClienteAsync(dto);

        // Assert: sin el descarte, el nombre nuevo se guardaría con la próxima operación de la pantalla
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*no puede ser inferior a la deuda*");
        _unitOfWork.Received(1).DescartarCambios();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ActualizarClienteAsync_ConflictoDeConcurrencia_LanzaConflictoConMensajeClaro()
    {
        // Arrange
        var clienteExistente = ClientesDePrueba.Crear(id: 3, razonSocialONombre: "Nombre Original", numeroDocumento: "30111111118", tipoDocumento: TipoDocumentoEnum.Cuit);

        var dto = new ActualizarClienteDto
        {
            IdCliente = 3,
            RazonSocialONombre = "Nombre Modificado",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-11111111-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m
        };

        _clienteRepository.GetByIdAsync(3, Arg.Any<CancellationToken>()).Returns(clienteExistente);
        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new ConflictoDeConcurrenciaException());

        // Act
        var act = async () => await _sut.ActualizarClienteAsync(dto);

        // Assert
        var excepcion = await act.Should().ThrowAsync<ConflictoDeConcurrenciaException>();
        excepcion.WithMessage("*Otro usuario modificó este cliente*");
        excepcion.And.InnerException.Should().BeOfType<ConflictoDeConcurrenciaException>();
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_ConflictoDeConcurrenciaEnElGuardado_DescartaYLanzaConflictoConMensajeClaro()
    {
        // Arrange
        ConfigurarCobranzaConFalloEnCaja(new ConflictoDeConcurrenciaException());

        // Act
        var act = async () => await _sut.RegistrarCobranzaAsync(NuevaCobranza());

        // Assert
        var excepcion = await act.Should().ThrowAsync<ConflictoDeConcurrenciaException>();
        excepcion.WithMessage("*La cuenta del cliente cambió en otra terminal*");
        _unitOfWork.Received(1).DescartarCambios();
        await _ticketPrinterService.DidNotReceiveWithAnyArgs().ImprimirReciboCobranzaAsync(default!, default);
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_CajaCerradaEnOtraTerminal_PasaSinCambiosYDescarta()
    {
        // Arrange
        ConfigurarCobranzaConFalloEnCaja(new CajaCerradaException("El turno de caja fue cerrado desde otra terminal."));

        // Act
        var act = async () => await _sut.RegistrarCobranzaAsync(NuevaCobranza());

        // Assert
        await act.Should().ThrowAsync<CajaCerradaException>().WithMessage("*cerrado desde otra terminal*");
        _unitOfWork.Received(1).DescartarCambios();
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_TurnoDeOtroCajero_LanzaTurnoAjenoSinImputarEnCaja()
    {
        // Arrange: el turno activo de la terminal es del usuario 1; cobra el usuario 2 (MT-14).
        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>())
            .Returns(new Retail.Application.DTOs.Caja.TurnoCajaDto
            {
                IdTurno = 1,
                IdUsuario = 1,
                NombreUsuario = "Ana Pérez",
                FechaApertura = DateTime.UtcNow.Date,
                SaldoInicial = 5000m,
                Estado = EstadoTurnoEnum.Abierto
            });

        // Act
        var act = async () => await _sut.RegistrarCobranzaAsync(NuevaCobranza() with { IdUsuario = 2 });

        // Assert
        await act.Should().ThrowAsync<TurnoAjenoException>().WithMessage("*Ana Pérez*");
        await _cajaService.DidNotReceiveWithAnyArgs().RegistrarIngresoCobranzaAsync(default, default, default, default);
    }

    private void ConfigurarCobranzaConFalloEnCaja(Exception fallo)
    {
        var cliente = ClientesDePrueba.Crear(id: 10, razonSocialONombre: "Papelería Central", tieneCuentaCorriente: true, limiteCredito: 50000m, saldoCuentaCorriente: 20000m);

        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>())
            .Returns(new Retail.Application.DTOs.Caja.TurnoCajaDto
            {
                IdTurno = 1,
                IdUsuario = 1,
                FechaApertura = DateTime.UtcNow.Date,
                SaldoInicial = 5000m,
                Estado = EstadoTurnoEnum.Abierto
            });

        _clienteRepository.GetByIdWithIncludesAsync(10, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Cliente, object>>[]>())
            .Returns(cliente);

        _cajaService.RegistrarIngresoCobranzaAsync(1, 8000m, MedioPagoEnum.Efectivo, Arg.Any<CancellationToken>())
            .ThrowsAsync(fallo);
    }

    private static RegistrarCobranzaDto NuevaCobranza()
    {
        return new RegistrarCobranzaDto
        {
            IdCliente = 10,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 8000m,
            MedioPago = MedioPagoEnum.Efectivo
        };
    }

    [Fact]
    public async Task BajaClienteAsync_ClienteValidoSinDeuda_MarcaComoEliminadoYPersiste()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 7, razonSocialONombre: "Cliente Para Borrar", saldoCuentaCorriente: 0m);

        _clienteRepository.GetByIdAsync(7, Arg.Any<CancellationToken>())
            .Returns(cliente);

        // Act
        await _sut.BajaClienteAsync(7);

        // Assert
        cliente.IsDeleted.Should().BeTrue();
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DebitarCuentaCorrienteAsync_ClienteValido_ImputaDebitoYPersiste()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 8, tieneCuentaCorriente: true, limiteCredito: 50000m, saldoCuentaCorriente: 10000m);

        _clienteRepository.GetByIdAsync(8, Arg.Any<CancellationToken>())
            .Returns(cliente);

        // Act
        await _sut.DebitarCuentaCorrienteAsync(8, 15000m);

        // Assert
        cliente.SaldoCuentaCorriente.Should().Be(25000m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_ConTurnoActivoValido_ReduceSaldoImputaEnCajaEmiteTicketYRetornaResultado()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 10, razonSocialONombre: "Papelería Central", tieneCuentaCorriente: true, limiteCredito: 50000m, saldoCuentaCorriente: 20000m);

        var turno = new Retail.Application.DTOs.Caja.TurnoCajaDto
        {
            IdTurno = 1,
            IdUsuario = 1,
            NombreUsuario = "admin",
            FechaApertura = DateTime.UtcNow.Date,
            SaldoInicial = 5000m,
            Estado = EstadoTurnoEnum.Abierto
        };

        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>())
            .Returns(turno);

        _clienteRepository.GetByIdWithIncludesAsync(10, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Cliente, object>>[]>())
            .Returns(cliente);

        var dto = new RegistrarCobranzaDto
        {
            IdCliente = 10,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 8000m,
            MedioPago = MedioPagoEnum.Efectivo,
            Referencia = "Recibo #101"
        };

        // Act
        var resultado = await _sut.RegistrarCobranzaAsync(dto);

        // Assert
        resultado.Should().NotBeNull();
        resultado.IdCliente.Should().Be(10);
        resultado.ClienteNombre.Should().Be("Papelería Central");
        resultado.MontoAbonado.Should().Be(8000m);
        resultado.SaldoAnterior.Should().Be(20000m);
        resultado.NuevoSaldo.Should().Be(12000m);
        resultado.MedioPago.Should().Be(MedioPagoEnum.Efectivo);
        resultado.Referencia.Should().Be("Recibo #101");

        cliente.SaldoCuentaCorriente.Should().Be(12000m);
        cliente.Cobranzas.Should().ContainSingle();

        await _cajaService.Received(1).RegistrarIngresoCobranzaAsync(1, 8000m, MedioPagoEnum.Efectivo, Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _ticketPrinterService.Received(1).ImprimirReciboCobranzaAsync(resultado, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_FallaLaImputacionEnCaja_DescartaLosCambiosYNoGuarda()
    {
        // Arrange: el cliente ya registró la cobranza cuando la caja la rechaza (turno cerrado desde otra terminal)
        var cliente = ClientesDePrueba.Crear(id: 10, razonSocialONombre: "Papelería Central", tieneCuentaCorriente: true, limiteCredito: 50000m, saldoCuentaCorriente: 20000m);

        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>())
            .Returns(new Retail.Application.DTOs.Caja.TurnoCajaDto
            {
                IdTurno = 1,
                IdUsuario = 1,
                FechaApertura = DateTime.UtcNow.Date,
                SaldoInicial = 5000m,
                Estado = EstadoTurnoEnum.Abierto
            });

        _clienteRepository.GetByIdWithIncludesAsync(10, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Cliente, object>>[]>())
            .Returns(cliente);

        _cajaService.RegistrarIngresoCobranzaAsync(1, 8000m, MedioPagoEnum.Efectivo, Arg.Any<CancellationToken>())
            .ThrowsAsync(new TurnoYaCerradoException("No se puede imputar cobranzas en un turno cerrado."));

        var dto = new RegistrarCobranzaDto
        {
            IdCliente = 10,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 8000m,
            MedioPago = MedioPagoEnum.Efectivo
        };

        // Act
        var act = async () => await _sut.RegistrarCobranzaAsync(dto);

        // Assert: sin el descarte, la deuda reducida y la cobranza se guardarían con la próxima operación
        await act.Should().ThrowAsync<TurnoYaCerradoException>();
        _unitOfWork.Received(1).DescartarCambios();
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await _ticketPrinterService.DidNotReceiveWithAnyArgs().ImprimirReciboCobranzaAsync(default!, default);
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_SinTurnoActivo_LanzaInvalidOperationException()
    {
        // Arrange
        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>())
            .Returns((Retail.Application.DTOs.Caja.TurnoCajaDto?)null);

        var dto = new RegistrarCobranzaDto
        {
            IdCliente = 1,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 1000m,
            MedioPago = MedioPagoEnum.Efectivo
        };

        // Act
        var act = async () => await _sut.RegistrarCobranzaAsync(dto);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*sin un turno de caja activo*");

        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_TurnoDiferenteAlActivo_LanzaInvalidOperationException()
    {
        // Arrange
        var turno = new Retail.Application.DTOs.Caja.TurnoCajaDto
        {
            IdTurno = 2,
            IdUsuario = 1,
            FechaApertura = DateTime.UtcNow.Date,
            SaldoInicial = 1000m,
            Estado = EstadoTurnoEnum.Abierto
        };

        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>())
            .Returns(turno);

        var dto = new RegistrarCobranzaDto
        {
            IdCliente = 1,
            IdTurno = 1, // Difiere del activo (2)
            IdUsuario = 1,
            Monto = 1000m,
            MedioPago = MedioPagoEnum.Efectivo
        };

        // Act
        var act = async () => await _sut.RegistrarCobranzaAsync(dto);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*no coincide con el turno activo*");
    }

    [Fact]
    public async Task RegistrarCobranzaAsync_SiFallaTicketPrinter_NoRevierteLaTransaccionFinanciera()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 4, razonSocialONombre: "Cliente Impresión Falla", tieneCuentaCorriente: true, saldoCuentaCorriente: 5000m);

        var turno = new Retail.Application.DTOs.Caja.TurnoCajaDto
        {
            IdTurno = 1,
            IdUsuario = 1,
            FechaApertura = DateTime.UtcNow.Date,
            SaldoInicial = 1000m,
            Estado = EstadoTurnoEnum.Abierto
        };

        _cajaService.ObtenerTurnoActivoAsync(Arg.Any<CancellationToken>()).Returns(turno);
        _clienteRepository.GetByIdWithIncludesAsync(4, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Cliente, object>>[]>())
            .Returns(cliente);

        _ticketPrinterService.When(x => x.ImprimirReciboCobranzaAsync(Arg.Any<CobranzaResultadoDto>(), Arg.Any<CancellationToken>()))
            .Do(_ => throw new IOException("Impresora de tickets fuera de línea."));

        var dto = new RegistrarCobranzaDto
        {
            IdCliente = 4,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 2000m,
            MedioPago = MedioPagoEnum.Efectivo
        };

        // Act
        var resultado = await _sut.RegistrarCobranzaAsync(dto);

        // Assert
        resultado.NuevoSaldo.Should().Be(3000m);
        cliente.SaldoCuentaCorriente.Should().Be(3000m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListarHistorialCobranzasAsync_ConCobranzas_RetornaListaOrdenadaDescendente()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 6, tieneCuentaCorriente: true, saldoCuentaCorriente: 0m);

        var cobranzaAntigua = new CobranzaCliente
        {
            Id = 1,
            IdCliente = 6,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 1000m,
            MedioPago = MedioPagoEnum.Efectivo,
            FechaHora = DateTime.UtcNow.AddDays(-2)
        };

        var cobranzaReciente = new CobranzaCliente
        {
            Id = 2,
            IdCliente = 6,
            IdTurno = 1,
            IdUsuario = 1,
            Monto = 2000m,
            MedioPago = MedioPagoEnum.TransferenciaQr,
            FechaHora = DateTime.UtcNow
        };

        cliente.Cobranzas.Add(cobranzaAntigua);
        cliente.Cobranzas.Add(cobranzaReciente);

        _clienteRepository.GetByIdWithIncludesAsync(6, Arg.Any<CancellationToken>(), Arg.Any<Expression<Func<Cliente, object>>[]>())
            .Returns(cliente);

        // Act
        var historial = await _sut.ListarHistorialCobranzasAsync(6);

        // Assert
        historial.Should().HaveCount(2);
        historial[0].IdCobranza.Should().Be(2); // La más reciente primero
        historial[1].IdCobranza.Should().Be(1);
    }

    [Fact]
    public async Task CrearClienteAsync_DniConPuntos_BuscaElDuplicadoPorLaFormaCanonica()
    {
        // Arrange: regresión de C-1. Antes "12.345.678" y "12345678" quedaban como dos clientes distintos.
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "pérez juan",
            TipoDocumento = TipoDocumentoEnum.Dni,
            NumeroDocumento = "12.345.678",
            CondicionIva = CondicionIvaEnum.ConsumidorFinal
        };

        Expression<Func<Cliente, bool>>? filtro = null;
        _clienteRepository.FindAsync(Arg.Do<Expression<Func<Cliente, bool>>>(f => filtro = f), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());

        // Act
        var resultado = await _sut.CrearClienteAsync(dto);

        // Assert
        var yaRegistrado = ClientesDePrueba.Crear(
            razonSocialONombre: "Pérez Juan",
            tipoDocumento: TipoDocumentoEnum.Dni,
            numeroDocumento: "12345678",
            condicionIva: CondicionIvaEnum.ConsumidorFinal);
        filtro!.Compile()(yaRegistrado).Should().BeTrue();
        resultado.NumeroDocumento.Should().Be("12345678");
        resultado.RazonSocialONombre.Should().Be("Pérez Juan");
    }

    [Fact]
    public async Task CrearClienteAsync_ConCuentaCorriente_LaHabilitaConElLimiteIndicado()
    {
        // Arrange
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "Escuela Normal",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30712345671",
            CondicionIva = CondicionIvaEnum.Exento,
            TieneCuentaCorriente = true,
            LimiteCredito = 80000m
        };
        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());

        // Act
        var resultado = await _sut.CrearClienteAsync(dto);

        // Assert
        resultado.TieneCuentaCorriente.Should().BeTrue();
        resultado.LimiteCredito.Should().Be(80000m);
        resultado.SaldoCuentaCorriente.Should().Be(0m);
    }

    [Fact]
    public async Task CrearClienteAsync_ConflictoDeUnicidadConOtraTerminal_LanzaMensajeDeDuplicado()
    {
        // Arrange
        var dto = new CrearClienteDto
        {
            RazonSocialONombre = "Distribuidora Norte",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-33445566-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto
        };
        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice único")));

        // Act
        var act = async () => await _sut.CrearClienteAsync(dto);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Ya existe un cliente activo*30334455668*");
    }

    [Fact]
    public async Task ActualizarClienteAsync_ConflictoDeUnicidadConOtraTerminal_LanzaMensajeDeDuplicado()
    {
        // Arrange
        var cliente = ClientesDePrueba.Crear(id: 3, razonSocialONombre: "Original", numeroDocumento: "30111111118", tipoDocumento: TipoDocumentoEnum.Cuit);
        var dto = new ActualizarClienteDto
        {
            IdCliente = 3,
            RazonSocialONombre = "Modificado",
            TipoDocumento = TipoDocumentoEnum.Cuit,
            NumeroDocumento = "30-33445566-8",
            CondicionIva = CondicionIvaEnum.ResponsableInscripto,
            TieneCuentaCorriente = false,
            LimiteCredito = 0m
        };
        _clienteRepository.GetByIdAsync(3, Arg.Any<CancellationToken>()).Returns(cliente);
        _clienteRepository.FindAsync(Arg.Any<Expression<Func<Cliente, bool>>>(), Arg.Any<CancellationToken>())
            .Returns(new List<Cliente>());
        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new RestriccionDeUnicidadException("choque", new InvalidOperationException("índice único")));

        // Act
        var act = async () => await _sut.ActualizarClienteAsync(dto);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Ya existe otro cliente activo*30334455668*");
    }
}
