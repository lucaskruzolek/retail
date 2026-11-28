using FluentAssertions;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Xunit;

namespace Retail.Domain.UnitTests.Exceptions;

public class DomainExceptionsTests
{
    [Fact]
    public void ReceptorNoIdentificadoException_DebeRetenerTotalYTope()
    {
        var ex = new ReceptorNoIdentificadoException(total: 500_000m, tope: 417_288m);

        ex.Total.Should().Be(500_000m);
        ex.Tope.Should().Be(417_288m);
        ex.Message.Should().Contain("cliente");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void TerminalSinPuntoVentaException_DebeRetenerElNombreYPedirAsignarloEnAjustes()
    {
        var ex = new TerminalSinPuntoVentaException("Mostrador 1");

        ex.NombreTerminal.Should().Be("Mostrador 1");
        ex.Message.Should().Contain("Mostrador 1").And.Contain("Ajustes");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void TransicionComprobanteFiscalInvalidaException_DebeRetenerElEstadoActual()
    {
        var ex = new TransicionComprobanteFiscalInvalidaException(EstadoComprobanteFiscalEnum.Autorizado, "rechazar");

        ex.EstadoActual.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        ex.Message.Should().Contain("Autorizado");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void StockInsuficienteException_DebeRetenerPropiedadesDelError()
    {
        var ex = new StockInsuficienteException(articuloId: 42, stockActual: 5, cantidadSolicitada: 10);

        ex.ArticuloId.Should().Be(42);
        ex.StockActual.Should().Be(5);
        ex.CantidadSolicitada.Should().Be(10);
        ex.Message.Should().Contain("42");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void CajaCerradaException_DebeHeredarDeDomainExceptionConMensajePorDefecto()
    {
        var ex = new CajaCerradaException();

        ex.Message.Should().NotBeNullOrWhiteSpace();
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void LimiteCreditoExcedidoException_DebeRetenerDatosDeCuentaCorriente()
    {
        var ex = new LimiteCreditoExcedidoException(
            clienteId: 9,
            saldoActual: 8000m,
            limiteCredito: 10000m,
            montoSolicitado: 3000m);

        ex.ClienteId.Should().Be(9);
        ex.SaldoActual.Should().Be(8000m);
        ex.LimiteCredito.Should().Be(10000m);
        ex.MontoSolicitado.Should().Be(3000m);
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void TurnoYaAbiertoException_DebeRetenerIdTurnoActivo()
    {
        var ex = new TurnoYaAbiertoException(turnoActivoId: 15);

        ex.TurnoActivoId.Should().Be(15);
        ex.Message.Should().Contain("15");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void SaldoCajaInsuficienteException_DebeRetenerMontosYTurno()
    {
        var ex = new SaldoCajaInsuficienteException(turnoId: 3, saldoDisponible: 5000m, montoRetiro: 12000m);

        ex.TurnoId.Should().Be(3);
        ex.SaldoDisponible.Should().Be(5000m);
        ex.MontoRetiro.Should().Be(12000m);
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void TurnoYaCerradoException_DebeRetenerIdTurno()
    {
        var ex = new TurnoYaCerradoException(turnoId: 8);

        ex.TurnoId.Should().Be(8);
        ex.Message.Should().Contain("8");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void CuentaCorrienteNoHabilitadaException_DebeRetenerIdCliente()
    {
        var ex = new CuentaCorrienteNoHabilitadaException(clienteId: 77);

        ex.ClienteId.Should().Be(77);
        ex.Message.Should().Contain("77");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void CobranzaExcedeDeudaException_DebeRetenerDatosDeuda()
    {
        var ex = new CobranzaExcedeDeudaException(clienteId: 12, saldoDeudor: 4000m, montoCobranza: 6000m);

        ex.ClienteId.Should().Be(12);
        ex.SaldoDeudor.Should().Be(4000m);
        ex.MontoCobranza.Should().Be(6000m);
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void TransicionPresupuestoInvalidaException_DebeRetenerEstadoActualYOperacion()
    {
        var ex = new TransicionPresupuestoInvalidaException(EstadoPresupuestoEnum.Convertido, "anular");

        ex.EstadoActual.Should().Be(EstadoPresupuestoEnum.Convertido);
        ex.Message.Should().Contain("anular").And.Contain("Convertido");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void MontoPagoInsuficienteException_DebeCalcularFaltanteCorrectamente()
    {
        var ex = new MontoPagoInsuficienteException(totalVenta: 10000m, totalPagado: 7500m);

        ex.TotalVenta.Should().Be(10000m);
        ex.TotalPagado.Should().Be(7500m);
        ex.Faltante.Should().Be(2500m);
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void VentaVaciaException_DebeTenerMensajePorDefecto()
    {
        var ex = new VentaVaciaException();

        ex.Message.Should().NotBeNullOrWhiteSpace();
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void UltimoGerenteException_DebeRetenerIdUsuario()
    {
        var ex = new UltimoGerenteException(usuarioId: 1);

        ex.UsuarioId.Should().Be(1);
        ex.Message.Should().Contain("1");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void OperacionNoAutorizadaException_DebeConservarMensajeYSerDomainException()
    {
        var ex = new OperacionNoAutorizadaException("Sin permiso para gestionar Gerentes.");

        ex.Message.Should().Be("Sin permiso para gestionar Gerentes.");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void TransicionBackupInvalidaException_DebeRetenerEstadoYDescribirLaOperacion()
    {
        var ex = new TransicionBackupInvalidaException(EstadoBackupEnum.Fallido, "verificar");

        ex.EstadoActual.Should().Be(EstadoBackupEnum.Fallido);
        ex.Message.Should().Contain("verificar").And.Contain("Fallido");
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void CredencialesInvalidasException_DebeTenerMensajePorDefecto()
    {
        var ex = new CredencialesInvalidasException();

        ex.Message.Should().NotBeNullOrWhiteSpace();
        ex.Should().BeAssignableTo<DomainException>();
    }

    [Fact]
    public void UsuarioInactivoException_DebeRetenerNombreUsuario()
    {
        var ex = new UsuarioInactivoException(nombreUsuario: "juan_cajero");

        ex.NombreUsuario.Should().Be("juan_cajero");
        ex.Message.Should().Contain("juan_cajero");
        ex.Should().BeAssignableTo<DomainException>();
    }
}
