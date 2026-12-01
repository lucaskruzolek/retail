using FluentAssertions;
using NSubstitute;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Services;
using Retail.Application.UnitTests.TestData;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Application.UnitTests.Services;

/// <summary>
/// Alcance por rol del listado de ventas (Módulo 5.5, VF-13): la regla vive en el servicio de Aplicación y no solo en
/// la vista. La consulta SQL se simula con NSubstitute: acá solo importa con qué filtros se la invoca.
/// </summary>
public class VentaConsultaServiceTests
{
    private const int IdGerente = 1;
    private const int IdCajero = 2;
    private const int IdTerminalLocal = 5;
    private const int IdTurnoAbierto = 31;

    private readonly IVentaQueryService _consultas = Substitute.For<IVentaQueryService>();
    private readonly RepositorioEnMemoria<Usuario> _usuarios = new();
    private readonly ITurnoQueryService _turnos = Substitute.For<ITurnoQueryService>();
    private readonly ITerminalLocal _terminalLocal = Substitute.For<ITerminalLocal>();
    private readonly VentaConsultaService _sut;
    private ConsultaVentasDto? _consultaRecibida;

    public VentaConsultaServiceTests()
    {
        _usuarios.Con(CrearUsuario(IdGerente, RolUsuarioEnum.Gerente), CrearUsuario(IdCajero, RolUsuarioEnum.Cajero));
        _terminalLocal.IdTerminal.Returns(IdTerminalLocal);
        _consultas.ListarAsync(Arg.Any<ConsultaVentasDto>(), Arg.Any<CancellationToken>()).Returns(ci =>
        {
            _consultaRecibida = ci.Arg<ConsultaVentasDto>();
            return Task.FromResult(new VentasPaginadasDto { Total = 1, Pagina = _consultaRecibida.Pagina });
        });

        _sut = new VentaConsultaService(_consultas, _usuarios, _turnos, _terminalLocal);
    }

    [Fact]
    public async Task ListarAsync_Gerente_PasaLaConsultaTalCual()
    {
        // Arrange
        var consulta = new ConsultaVentasDto
        {
            Pagina = 2,
            TamanoPagina = 50,
            IdTurno = 8,
            Desde = new DateOnly(2026, 11, 1),
            Hasta = new DateOnly(2026, 11, 30),
            Estados = [EstadoFiscalVentaEnum.NoFacturada, EstadoFiscalVentaEnum.Rechazada],
            IdCliente = 4,
            NumeroVenta = 77
        };

        // Act
        var resultado = await _sut.ListarAsync(IdGerente, consulta);

        // Assert
        _consultaRecibida.Should().BeSameAs(consulta);
        resultado.Total.Should().Be(1);
        await _turnos.DidNotReceiveWithAnyArgs().ObtenerAbiertoDeTerminalAsync(default, default);
    }

    [Fact]
    public async Task ListarAsync_CajeroConTurnoAbierto_ForzaElTurnoEIgnoraLasFechas()
    {
        // Arrange: el cajero intenta ver otro turno y un rango de fechas
        TurnoAbierto(IdTurnoAbierto);
        var consulta = new ConsultaVentasDto
        {
            Pagina = 3,
            TamanoPagina = 10,
            IdTurno = 8,
            Desde = new DateOnly(2026, 1, 1),
            Hasta = new DateOnly(2026, 12, 31),
            Estados = [EstadoFiscalVentaEnum.Autorizada],
            IdCliente = 4,
            NumeroVenta = 77
        };

        // Act
        await _sut.ListarAsync(IdCajero, consulta);

        // Assert: se fuerza el turno y se descartan las fechas; el resto de los filtros se respeta
        _consultaRecibida.Should().NotBeNull();
        _consultaRecibida!.IdTurno.Should().Be(IdTurnoAbierto);
        _consultaRecibida.Desde.Should().BeNull();
        _consultaRecibida.Hasta.Should().BeNull();
        _consultaRecibida.Pagina.Should().Be(3);
        _consultaRecibida.TamanoPagina.Should().Be(10);
        _consultaRecibida.Estados.Should().Equal(EstadoFiscalVentaEnum.Autorizada);
        _consultaRecibida.IdCliente.Should().Be(4);
        _consultaRecibida.NumeroVenta.Should().Be(77);
    }

    [Fact]
    public async Task ListarAsync_CajeroSinTurnoAbierto_DevuelveUnaPaginaVaciaSinConsultar()
    {
        // Arrange
        _turnos.ObtenerAbiertoDeTerminalAsync(IdTerminalLocal, Arg.Any<CancellationToken>()).Returns((TurnoCajaDto?)null);

        // Act
        var resultado = await _sut.ListarAsync(IdCajero, new ConsultaVentasDto { Pagina = 2, TamanoPagina = 15 });

        // Assert
        resultado.Items.Should().BeEmpty();
        resultado.Total.Should().Be(0);
        resultado.Pagina.Should().Be(2);
        resultado.TamanoPagina.Should().Be(15);
        await _consultas.DidNotReceiveWithAnyArgs().ListarAsync(default!, default);
    }

    [Fact]
    public async Task ListarAsync_CajeroEnUnaPcSinTerminalActivada_DevuelveUnaPaginaVacia()
    {
        // Arrange
        _terminalLocal.IdTerminal.Returns((int?)null);

        // Act
        var resultado = await _sut.ListarAsync(IdCajero, new ConsultaVentasDto());

        // Assert
        resultado.Items.Should().BeEmpty();
        await _consultas.DidNotReceiveWithAnyArgs().ListarAsync(default!, default);
    }

    [Fact]
    public async Task ListarAsync_ActorInexistente_LanzaOperacionNoAutorizada()
    {
        var accion = async () => await _sut.ListarAsync(99, new ConsultaVentasDto());

        await accion.Should().ThrowAsync<OperacionNoAutorizadaException>();
        await _consultas.DidNotReceiveWithAnyArgs().ListarAsync(default!, default);
    }

    private void TurnoAbierto(int idTurno)
    {
        _turnos.ObtenerAbiertoDeTerminalAsync(IdTerminalLocal, Arg.Any<CancellationToken>()).Returns(new TurnoCajaDto
        {
            IdTurno = idTurno,
            IdUsuario = IdCajero,
            FechaApertura = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc),
            SaldoInicial = 0m,
            Estado = EstadoTurnoEnum.Abierto
        });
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
}
