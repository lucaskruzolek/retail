using FluentAssertions;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.UnitTests.TestData;
using Retail.Domain.ValueObjects;
using Xunit;

namespace Retail.Domain.UnitTests.Entities;

public class ComprobanteFiscalTests
{
    private const string Cae = "74123456789012";
    private static readonly DateTime Ahora = new(2026, 11, 28, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Hoy = new(2026, 11, 28);

    private static ReceptorFiscal ReceptorRi()
    {
        return ReceptorFiscal.Desde(ClientesDePrueba.Crear(condicionIva: CondicionIvaEnum.ResponsableInscripto));
    }

    private static ComprobanteFiscal Pendiente(
        TipoComprobanteFiscalEnum tipo = TipoComprobanteFiscalEnum.FacturaB,
        ReceptorFiscal? receptor = null)
    {
        return ComprobanteFiscal.Crear(7, tipo, 3, receptor ?? ReceptorFiscal.ConsumidorFinalAnonimo(), 1000m);
    }

    private static ComprobanteFiscal Incierto()
    {
        var comprobante = Pendiente();
        comprobante.ReservarNumero(15, Ahora);
        return comprobante;
    }

    private static ComprobanteFiscal Autorizado()
    {
        var comprobante = Incierto();
        comprobante.Autorizar(Cae, Hoy.AddDays(10), Hoy, Ahora);
        return comprobante;
    }

    private static ComprobanteFiscal Rechazado()
    {
        var comprobante = Incierto();
        comprobante.Rechazar("Documento inválido", Ahora);
        return comprobante;
    }

    // ───────────────────── Crear ─────────────────────

    [Fact]
    public void CrearParaLiquidacion_ConDatosValidos_PerteneceALaLiquidacionYNoAUnaVenta()
    {
        var comprobante = ComprobanteFiscal.CrearParaLiquidacion(
            9, TipoComprobanteFiscalEnum.FacturaB, 3, ReceptorFiscal.ConsumidorFinalAnonimo(), 1000m);

        comprobante.IdLiquidacion.Should().Be(9);
        comprobante.IdVenta.Should().BeNull();
        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
    }

    [Fact]
    public void Crear_ConDatosValidos_QuedaPendienteDeEmisionSinNumero()
    {
        var receptor = ReceptorFiscal.ConsumidorFinalAnonimo();

        var comprobante = ComprobanteFiscal.Crear(7, TipoComprobanteFiscalEnum.FacturaB, 3, receptor, 1000m);

        comprobante.IdVenta.Should().Be(7);
        comprobante.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaB);
        comprobante.PuntoVenta.Should().Be(3);
        comprobante.Receptor.Should().BeSameAs(receptor);
        comprobante.ImporteTotal.Should().Be(1000m);
        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        comprobante.NumeroComprobante.Should().BeNull();
        comprobante.Cae.Should().BeNull();
        comprobante.CantidadIntentos.Should().Be(0);
        comprobante.EstaAutorizado.Should().BeFalse();
        comprobante.RequiereConciliacion.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, 3, 1000, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(7, 0, 1000, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(7, 100000, 1000, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(7, 3, 0, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(7, 3, -1, TipoComprobanteFiscalEnum.FacturaB)]
    [InlineData(7, 3, 1000, (TipoComprobanteFiscalEnum)99)]
    public void Crear_ConDatosInvalidos_LanzaDomainException(
        int idVenta,
        int puntoVenta,
        int importe,
        TipoComprobanteFiscalEnum tipo)
    {
        var act = () => ComprobanteFiscal.Crear(
            idVenta, tipo, puntoVenta, ReceptorFiscal.ConsumidorFinalAnonimo(), importe);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Crear_ConReceptorNulo_LanzaDomainException()
    {
        var act = () => ComprobanteFiscal.Crear(7, TipoComprobanteFiscalEnum.FacturaB, 3, null!, 1000m);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Crear_FacturaAConReceptorRiConCuit_Funciona()
    {
        var comprobante = Pendiente(TipoComprobanteFiscalEnum.FacturaA, ReceptorRi());

        comprobante.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaA);
    }

    [Fact]
    public void Crear_FacturaAConReceptorAnonimo_LanzaDomainException()
    {
        var act = () => Pendiente(TipoComprobanteFiscalEnum.FacturaA);

        act.Should().Throw<DomainException>().WithMessage("*Factura A*");
    }

    [Fact]
    public void Crear_FacturaAConReceptorRiSinCuit_LanzaDomainException()
    {
        var cliente = ClientesDePrueba.Crear(
            razonSocialONombre: "Ana Pérez",
            tipoDocumento: TipoDocumentoEnum.Dni,
            numeroDocumento: "30123456",
            condicionIva: CondicionIvaEnum.ConsumidorFinal);
        typeof(Cliente).GetProperty(nameof(cliente.CondicionIva))!
            .SetValue(cliente, CondicionIvaEnum.ResponsableInscripto);

        var act = () => Pendiente(TipoComprobanteFiscalEnum.FacturaA, ReceptorFiscal.Desde(cliente));

        act.Should().Throw<DomainException>();
    }

    // ───────────────────── ReservarNumero ─────────────────────

    [Fact]
    public void ReservarNumero_DesdePendiente_PasaAIncierto()
    {
        var comprobante = Pendiente();

        comprobante.ReservarNumero(15, Ahora);

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        comprobante.NumeroComprobante.Should().Be(15);
        comprobante.CantidadIntentos.Should().Be(1);
        comprobante.FechaUltimoIntento.Should().Be(Ahora);
        comprobante.RequiereConciliacion.Should().BeTrue();
    }

    [Fact]
    public void ReservarNumero_NumeroMenorAUno_LanzaDomainException()
    {
        var act = () => Pendiente().ReservarNumero(0, Ahora);

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void ReservarNumero_DesdeIncierto_LanzaTransicionInvalida()
    {
        var act = () => Incierto().ReservarNumero(16, Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    // ───────────────────── Autorizar ─────────────────────

    [Fact]
    public void Autorizar_DesdeIncierto_GuardaCaeYPasaAAutorizado()
    {
        var comprobante = Incierto();
        comprobante.RegistrarIntentoFallido("timeout", Ahora);

        comprobante.Autorizar(Cae, Hoy.AddDays(10), Hoy, Ahora.AddMinutes(1));

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Autorizado);
        comprobante.Cae.Should().Be(Cae);
        comprobante.FechaVtoCae.Should().Be(Hoy.AddDays(10));
        comprobante.FechaComprobante.Should().Be(Hoy);
        comprobante.FechaAutorizacion.Should().Be(Ahora.AddMinutes(1));
        comprobante.MotivoUltimoError.Should().BeNull();
        comprobante.EstaAutorizado.Should().BeTrue();
        comprobante.RequiereConciliacion.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234567890123")]
    [InlineData("123456789012345")]
    [InlineData("1234567890123A")]
    public void Autorizar_CaeInvalido_LanzaDomainException(string cae)
    {
        var act = () => Incierto().Autorizar(cae, Hoy, Hoy, Ahora);

        act.Should().Throw<DomainException>().WithMessage("*CAE*");
    }

    [Fact]
    public void Autorizar_DesdePendiente_LanzaTransicionInvalida()
    {
        var act = () => Pendiente().Autorizar(Cae, Hoy, Hoy, Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    [Fact]
    public void Autorizar_DesdeAutorizado_LanzaTransicionInvalida()
    {
        var act = () => Autorizado().Autorizar(Cae, Hoy, Hoy, Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    // ───────────────────── LiberarNumero / Rechazar ─────────────────────

    [Fact]
    public void LiberarNumero_DesdeIncierto_VuelveAPendienteSinNumero()
    {
        var comprobante = Incierto();

        comprobante.LiberarNumero("ARCA no registró el número", Ahora.AddMinutes(2));

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        comprobante.NumeroComprobante.Should().BeNull();
        comprobante.MotivoUltimoError.Should().Be("ARCA no registró el número");
        comprobante.CantidadIntentos.Should().Be(1);
    }

    [Fact]
    public void LiberarNumero_DesdePendiente_LanzaTransicionInvalida()
    {
        var act = () => Pendiente().LiberarNumero("x", Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    [Fact]
    public void Rechazar_DesdeIncierto_PasaARechazadoSinNumero()
    {
        var comprobante = Incierto();

        comprobante.Rechazar("DocNro inválido", Ahora);

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Rechazado);
        comprobante.NumeroComprobante.Should().BeNull();
        comprobante.MotivoUltimoError.Should().Be("DocNro inválido");
    }

    [Fact]
    public void Rechazar_DesdeAutorizado_LanzaTransicionInvalida()
    {
        var act = () => Autorizado().Rechazar("x", Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    [Fact]
    public void Rechazar_DesdePendiente_LanzaTransicionInvalida()
    {
        var act = () => Pendiente().Rechazar("x", Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    // ───────────────────── RegistrarIntentoFallido ─────────────────────

    [Fact]
    public void RegistrarIntentoFallido_DesdePendiente_SumaIntentoYConservaElEstado()
    {
        var comprobante = Pendiente();

        comprobante.RegistrarIntentoFallido("sin conexión", Ahora);

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        comprobante.CantidadIntentos.Should().Be(1);
        comprobante.MotivoUltimoError.Should().Be("sin conexión");
        comprobante.FechaUltimoIntento.Should().Be(Ahora);
    }

    [Fact]
    public void RegistrarIntentoFallido_DesdeIncierto_SigueIncierto()
    {
        var comprobante = Incierto();

        comprobante.RegistrarIntentoFallido("timeout", Ahora.AddMinutes(1));

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.Incierto);
        comprobante.NumeroComprobante.Should().Be(15);
        comprobante.CantidadIntentos.Should().Be(2);
    }

    [Fact]
    public void RegistrarIntentoFallido_DesdeAutorizado_LanzaTransicionInvalida()
    {
        var act = () => Autorizado().RegistrarIntentoFallido("x", Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    [Fact]
    public void RegistrarIntentoFallido_DesdeRechazado_LanzaTransicionInvalida()
    {
        var act = () => Rechazado().RegistrarIntentoFallido("x", Ahora);

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    // ───────────────────── Rearmar ─────────────────────

    [Fact]
    public void Rearmar_DesdeRechazado_VuelveAPendienteConNuevoTipoYReceptor()
    {
        var comprobante = Rechazado();
        var receptor = ReceptorRi();

        comprobante.Rearmar(TipoComprobanteFiscalEnum.FacturaA, receptor);

        comprobante.Estado.Should().Be(EstadoComprobanteFiscalEnum.PendienteDeEmision);
        comprobante.TipoComprobante.Should().Be(TipoComprobanteFiscalEnum.FacturaA);
        comprobante.Receptor.Should().BeSameAs(receptor);
    }

    [Fact]
    public void Rearmar_FacturaAConReceptorAnonimo_LanzaDomainException()
    {
        var act = () => Rechazado().Rearmar(TipoComprobanteFiscalEnum.FacturaA, ReceptorFiscal.ConsumidorFinalAnonimo());

        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Rearmar_DesdeIncierto_LanzaTransicionInvalida()
    {
        var act = () => Incierto().Rearmar(TipoComprobanteFiscalEnum.FacturaB, ReceptorFiscal.ConsumidorFinalAnonimo());

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    [Fact]
    public void Rearmar_DesdePendiente_LanzaTransicionInvalida()
    {
        var act = () => Pendiente().Rearmar(TipoComprobanteFiscalEnum.FacturaB, ReceptorFiscal.ConsumidorFinalAnonimo());

        act.Should().Throw<TransicionComprobanteFiscalInvalidaException>();
    }

    // ───────────────────── Motivo ─────────────────────

    [Fact]
    public void RegistrarIntentoFallido_MotivoLargoConEspacios_SeRecortaYTruncaA500()
    {
        var comprobante = Pendiente();

        comprobante.RegistrarIntentoFallido("  " + new string('x', 600) + "  ", Ahora);

        comprobante.MotivoUltimoError.Should().HaveLength(ComprobanteFiscal.LongitudMaximaMotivo);
        comprobante.MotivoUltimoError.Should().StartWith("x");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RegistrarIntentoFallido_MotivoVacio_LanzaDomainException(string motivo)
    {
        var act = () => Pendiente().RegistrarIntentoFallido(motivo, Ahora);

        act.Should().Throw<DomainException>();
    }
}
