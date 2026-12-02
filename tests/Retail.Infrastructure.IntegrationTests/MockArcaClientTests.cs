using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Pruebas del emulador de ARCA (FE-26): talonarios en memoria, la regla del próximo número y los escenarios de falla
/// que ejercitan la conciliación.
/// </summary>
public class MockArcaClientTests
{
    private const string Cuit = "20123456786";
    private const int PuntoVenta = 3;

    private readonly MockArcaClient _sut = new(NullLogger<MockArcaClient>.Instance)
    {
        LatenciaSimuladaMs = 0
    };

    [Fact]
    public async Task ObtenerUltimoAutorizadoAsync_TalonarioNuevo_RetornaCero()
    {
        // Act
        var resultado = await _sut.ObtenerUltimoAutorizadoAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB);

        // Assert
        resultado.Exitoso.Should().BeTrue();
        resultado.Numero.Should().Be(0);
    }

    [Fact]
    public async Task SolicitarCaeAsync_ProximoNumero_AutorizaConCaeDeCatorceDigitosYAvanzaElTalonario()
    {
        // Act
        var respuesta = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));
        var ultimo = await _sut.ObtenerUltimoAutorizadoAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB);

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Autorizado);
        respuesta.Cae.Should().MatchRegex(@"^\d{14}$");
        respuesta.NumeroComprobante.Should().Be(1);
        respuesta.FechaVtoCae.Should().Be(new DateOnly(2026, 12, 8));
        ultimo.Numero.Should().Be(1);
    }

    [Fact]
    public async Task SolicitarCaeAsync_MismoComprobanteEnOtroMock_GeneraElMismoCae()
    {
        // Arrange
        var otro = new MockArcaClient(NullLogger<MockArcaClient>.Instance) { LatenciaSimuladaMs = 0 };

        // Act
        var primero = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));
        var segundo = await otro.SolicitarCaeAsync(Solicitud(numero: 1));

        // Assert
        primero.Cae.Should().Be(segundo.Cae);
    }

    [Fact]
    public async Task SolicitarCaeAsync_NumeroSaltado_RetornaNumeroOcupadoConCodigo10016()
    {
        // Act
        var respuesta = await _sut.SolicitarCaeAsync(Solicitud(numero: 5));

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.NumeroOcupado);
        respuesta.Codigos.Should().Contain("10016");
    }

    [Fact]
    public async Task SolicitarCaeAsync_NumeroYaAutorizado_RetornaNumeroOcupado()
    {
        // Arrange
        await _sut.SolicitarCaeAsync(Solicitud(numero: 1));

        // Act
        var respuesta = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.NumeroOcupado);
    }

    [Fact]
    public async Task SolicitarCaeAsync_TalonariosDistintos_LlevanNumeracionIndependiente()
    {
        // Arrange
        await _sut.SolicitarCaeAsync(Solicitud(numero: 1));

        // Act
        var otroTipo = await _sut.SolicitarCaeAsync(Solicitud(numero: 1, tipo: TipoComprobanteFiscalEnum.FacturaA));
        var otroPuntoVenta = await _sut.SolicitarCaeAsync(Solicitud(numero: 1, puntoVenta: 4));

        // Assert
        otroTipo.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Autorizado);
        otroPuntoVenta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Autorizado);
    }

    [Fact]
    public async Task SolicitarCaeAsync_AutorizarSinResponder_AutorizaElNumeroPeroRetornaIncierto()
    {
        // Arrange
        _sut.AutorizarSinResponder = true;

        // Act
        var respuesta = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));
        var ultimo = await _sut.ObtenerUltimoAutorizadoAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB);

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Incierto);
        respuesta.Cae.Should().BeNull();
        ultimo.Numero.Should().Be(1);
        _sut.AutorizarSinResponder.Should().BeFalse("el escenario vale solo para la próxima solicitud");
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_TrasAutorizarSinResponder_EncuentraElComprobanteConSusDatos()
    {
        // Arrange
        _sut.AutorizarSinResponder = true;
        var solicitud = Solicitud(numero: 1);
        await _sut.SolicitarCaeAsync(solicitud);

        // Act
        var consulta = await _sut.ConsultarComprobanteAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB, 1);

        // Assert
        consulta.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.Existe);
        consulta.Cae.Should().MatchRegex(@"^\d{14}$");
        consulta.FechaVtoCae.Should().Be(new DateOnly(2026, 12, 8));
        consulta.FechaComprobante.Should().Be(solicitud.FechaComprobante);
        consulta.ImporteTotal.Should().Be(1210m);
        consulta.TipoDocumentoReceptor.Should().BeNull();
        consulta.NumeroDocumentoReceptor.Should().BeNull();
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_NumeroMayorAlUltimo_RetornaNoExiste()
    {
        // Arrange
        await _sut.SolicitarCaeAsync(Solicitud(numero: 1));

        // Act
        var consulta = await _sut.ConsultarComprobanteAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB, 2);

        // Assert
        consulta.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.NoExiste);
    }

    [Fact]
    public async Task SolicitarCaeAsync_RechazarProximaSolicitud_RechazaSinAutorizarYLaSiguienteFunciona()
    {
        // Arrange
        _sut.RechazarProximaSolicitud = true;

        // Act
        var rechazada = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));
        var ultimo = await _sut.ObtenerUltimoAutorizadoAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB);
        var siguiente = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));

        // Assert
        rechazada.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Rechazado);
        rechazada.Motivo.Should().NotBeNullOrWhiteSpace();
        ultimo.Numero.Should().Be(0);
        siguiente.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Autorizado);
    }

    [Fact]
    public async Task Operaciones_ConServicioCaido_InformanLaFallaSegunCadaContrato()
    {
        // Arrange
        _sut.SimularCaidaServicio = true;

        // Act
        var salud = await _sut.VerificarSaludAsync();
        var ultimo = await _sut.ObtenerUltimoAutorizadoAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB);
        var solicitud = await _sut.SolicitarCaeAsync(Solicitud(numero: 1));
        var consulta = await _sut.ConsultarComprobanteAsync(Cuit, PuntoVenta, TipoComprobanteFiscalEnum.FacturaB, 1);

        // Assert
        salud.Should().BeFalse();
        ultimo.Exitoso.Should().BeFalse();
        solicitud.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.NoEnviado);
        consulta.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.Indeterminado);
    }

    [Fact]
    public async Task VerificarSaludAsync_ServicioActivo_RetornaVerdadero()
    {
        // Act
        var salud = await _sut.VerificarSaludAsync();

        // Assert
        salud.Should().BeTrue();
    }

    [Fact]
    public async Task SolicitarCaeAsync_ConcurrentesPorElMismoNumero_AutorizaSoloUna()
    {
        // Act
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _sut.SolicitarCaeAsync(Solicitud(numero: 1))));

        // Assert
        respuestas.Count(r => r.Resultado == ResultadoSolicitudFiscalEnum.Autorizado).Should().Be(1);
        respuestas.Count(r => r.Resultado == ResultadoSolicitudFiscalEnum.NumeroOcupado).Should().Be(19);
    }

    [Theory]
    [InlineData(MockArcaClient.CuitMuestraResponsableInscripto, CondicionIvaEnum.ResponsableInscripto, true)]
    [InlineData(MockArcaClient.CuitMuestraMonotributista, CondicionIvaEnum.Monotributo, true)]
    [InlineData(MockArcaClient.CuitMuestraExento, CondicionIvaEnum.Exento, true)]
    [InlineData(MockArcaClient.CuitMuestraClaveInactiva, CondicionIvaEnum.ConsumidorFinal, false)]
    public async Task ConsultarPadronAsync_CuitDeMuestra_RetornaSuCondicionYEstadoDeClave(
        string cuitConsultado,
        CondicionIvaEnum condicion,
        bool claveActiva)
    {
        // Act
        var resultado = await _sut.ConsultarPadronAsync(Cuit, cuitConsultado);

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.Encontrado);
        resultado.Datos.Should().NotBeNull();
        resultado.Datos!.CondicionIva.Should().Be(condicion);
        resultado.Datos.ClaveActiva.Should().Be(claveActiva);
        resultado.Datos.RazonSocialONombre.Should().NotBeNullOrWhiteSpace();
        resultado.Datos.DomicilioFiscal.Should().NotBeNullOrWhiteSpace();
        (resultado.Advertencias.Count > 0).Should().Be(!claveActiva);
    }

    [Fact]
    public async Task ConsultarPadronAsync_CuitResponsableInscripto_RetornaRazonSocialYDomicilioDeCordoba()
    {
        // Act
        var resultado = await _sut.ConsultarPadronAsync(Cuit, MockArcaClient.CuitMuestraResponsableInscripto);

        // Assert
        resultado.Datos!.RazonSocialONombre.Should().Be("LIBRERIA EJEMPLO SRL");
        resultado.Datos.DomicilioFiscal.Should().Be("SAN MARTIN 456, CORDOBA, CORDOBA");
    }

    [Fact]
    public async Task ConsultarPadronAsync_CuitDesconocido_RetornaNoEncontrado()
    {
        // Act
        var resultado = await _sut.ConsultarPadronAsync(Cuit, "27239676931");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoEncontrado);
        resultado.Datos.Should().BeNull();
        resultado.Motivo.Should().Be("ARCA no informa datos para el CUIT consultado.");
    }

    [Fact]
    public async Task ConsultarPadronAsync_ServicioCaido_RetornaNoDisponible()
    {
        // Arrange
        _sut.SimularCaidaServicio = true;

        // Act
        var resultado = await _sut.ConsultarPadronAsync(Cuit, MockArcaClient.CuitMuestraResponsableInscripto);

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
    }

    [Theory]
    [InlineData(MockArcaClient.CuitMuestraResponsableInscripto)]
    [InlineData(MockArcaClient.CuitMuestraMonotributista)]
    [InlineData(MockArcaClient.CuitMuestraExento)]
    [InlineData(MockArcaClient.CuitMuestraClaveInactiva)]
    public void CuitsDeMuestra_TodosSon_ValidosSegunModulo11(string cuit)
    {
        // Assert
        ReglasDocumento.EsCuitValido(cuit).Should().BeTrue();
    }

    private static SolicitudCaeDto Solicitud(
        int numero,
        TipoComprobanteFiscalEnum tipo = TipoComprobanteFiscalEnum.FacturaB,
        int puntoVenta = PuntoVenta)
    {
        return new SolicitudCaeDto
        {
            CuitEmisor = Cuit,
            TipoComprobante = tipo,
            PuntoVenta = puntoVenta,
            Numero = numero,
            FechaComprobante = new DateOnly(2026, 11, 28),
            IncluyeServicios = false,
            Receptor = ReceptorFiscal.ConsumidorFinalAnonimo(),
            Desglose = DesgloseIva.Calcular([new RenglonGravable(TratamientoIvaEnum.Gravado21, 1210m)], 0m, tipo)
        };
    }
}
