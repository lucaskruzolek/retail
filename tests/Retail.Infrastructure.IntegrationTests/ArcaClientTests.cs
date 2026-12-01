using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.ExternalServices.ArcaSdk;
using Retail.Infrastructure.IntegrationTests.TestData;
using Xunit;

namespace Retail.Infrastructure.IntegrationTests;

/// <summary>
/// Pruebas de <see cref="ArcaClient"/> (FE-27, FE-28, sección 6.2 del plan) con un manejador HTTP falso: verifican el
/// JSON que se envía al sidecar y cómo se interpreta cada respuesta, sin red ni sidecar.
/// </summary>
public sealed class ArcaClientTests : IDisposable
{
    private const string Cuit = "20123456786";

    private static readonly DateOnly Fecha = new(2026, 11, 28);

    private readonly ManejadorFalso _manejador = new();

    public void Dispose()
    {
        _manejador.Dispose();
    }

    [Fact]
    public async Task SolicitarCaeAsync_Respuesta200ConCae_RetornaAutorizado()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":41,"resultadoCierto":true}""");

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud(numero: 41));

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Autorizado);
        respuesta.Cae.Should().Be("74123456789012");
        respuesta.FechaVtoCae.Should().Be(new DateOnly(2026, 12, 8));
        respuesta.NumeroComprobante.Should().Be(41);
    }

    [Fact]
    public async Task SolicitarCaeAsync_Rechazo10016_RetornaNumeroOcupado()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.BadRequest, """{"success":false,"error":"[Error 10016] no es el próximo","code":"10016","codes":["10016"],"resultadoCierto":true}""");

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.NumeroOcupado);
        respuesta.Codigos.Should().Contain("10016");
    }

    [Fact]
    public async Task SolicitarCaeAsync_RechazoCiertoDeOtroCodigo_RetornaRechazadoConMotivoYCodigos()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.BadRequest, """{"success":false,"error":"[Error 10015] DocNro inválido","code":"10015","codes":["10015","10048"],"resultadoCierto":true}""");

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Rechazado);
        respuesta.Motivo.Should().Be("[Error 10015] DocNro inválido");
        respuesta.Codigos.Should().Equal("10015", "10048");
    }

    [Fact]
    public async Task SolicitarCaeAsync_Error500_RetornaIncierto()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.InternalServerError, """{"success":false,"error":"timeout SOAP","resultadoCierto":false}""");

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Incierto);
        respuesta.Motivo.Should().Be("timeout SOAP");
    }

    [Fact]
    public async Task SolicitarCaeAsync_400ConResultadoCiertoFalso_RetornaIncierto()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.BadRequest, """{"success":false,"error":"raro","resultadoCierto":false}""");

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Incierto);
    }

    [Fact]
    public async Task SolicitarCaeAsync_RespuestaIlegible_RetornaIncierto()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, "<html>no es json</html>");

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Incierto);
    }

    [Fact]
    public async Task SolicitarCaeAsync_TimeoutDelHttpClient_RetornaIncierto()
    {
        // Arrange: el HttpClient vence su propio timeout, que no es una cancelación del llamador
        _manejador.Lanzar(new TaskCanceledException("timeout", new TimeoutException()));

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Incierto);
    }

    [Fact]
    public async Task SolicitarCaeAsync_ConexionRechazada_RetornaNoEnviado()
    {
        // Arrange: el sidecar no escucha
        _manejador.Lanzar(new HttpRequestException("rechazada", new SocketException((int)SocketError.ConnectionRefused)));

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.NoEnviado);
    }

    [Fact]
    public async Task SolicitarCaeAsync_OtraFallaHttp_RetornaIncierto()
    {
        // Arrange
        _manejador.Lanzar(new HttpRequestException("conexión cortada", new IOException("reset")));

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Incierto);
    }

    [Fact]
    public async Task SolicitarCaeAsync_CancelaElLlamador_PropagaOperationCanceledException()
    {
        // Arrange
        _manejador.Lanzar(new TaskCanceledException("cancelada"));
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        // Act
        var accion = () => NuevoCliente().SolicitarCaeAsync(Solicitud(), cancelacion.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task SolicitarCaeAsync_EnProduccion_EnviaProductionComoBooleanoJson()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":1}""");

        // Act
        await NuevoCliente(new ArcaOptions { Produccion = true, RutaCertificado = "cert.crt", RutaClavePrivada = "clave.key" })
            .SolicitarCaeAsync(Solicitud());

        // Assert
        var raiz = _manejador.UltimoPedido.RootElement;
        raiz.GetProperty("production").ValueKind.Should().Be(JsonValueKind.True);
        raiz.GetProperty("cuit").GetString().Should().Be(Cuit);
        raiz.GetProperty("cert").GetString().Should().Be("cert.crt");
        raiz.GetProperty("key").GetString().Should().Be("clave.key");
        _manejador.UltimaRuta.Should().Be("/v1/facturar");
    }

    [Fact]
    public async Task SolicitarCaeAsync_EnHomologacion_EnviaProductionFalsoNoUnString()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":1}""");

        // Act
        await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        _manejador.UltimoPedido.RootElement.GetProperty("production").ValueKind.Should().Be(JsonValueKind.False);
    }

    [Fact]
    public async Task SolicitarCaeAsync_FacturaAConProductoGravado_ArmaElVoucherConIvaYDocumentoCuit()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":41}""");
        var cuitCliente = ClientesDePrueba.SiguienteCuit();
        var cliente = ClientesDePrueba.Crear(numeroDocumento: cuitCliente, condicionIva: CondicionIvaEnum.ResponsableInscripto);
        var solicitud = Solicitud(
            TipoComprobanteFiscalEnum.FacturaA,
            numero: 41,
            receptor: ReceptorFiscal.Desde(cliente),
            renglones: [new RenglonGravable(TratamientoIvaEnum.Gravado21, 12100m)]);

        // Act
        await NuevoCliente().SolicitarCaeAsync(solicitud);

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("CbteTipo").GetInt32().Should().Be(1);
        voucher.GetProperty("PtoVta").GetInt32().Should().Be(3);
        voucher.GetProperty("Concepto").GetInt32().Should().Be(1);
        voucher.GetProperty("DocTipo").GetInt32().Should().Be(80);
        voucher.GetProperty("DocNro").GetInt64().Should().Be(long.Parse(cuitCliente, CultureInfo.InvariantCulture));
        voucher.GetProperty("CondicionIVAReceptorId").GetInt32().Should().Be(1);
        voucher.GetProperty("CbteDesde").GetInt32().Should().Be(41);
        voucher.GetProperty("CbteHasta").GetInt32().Should().Be(41);
        voucher.GetProperty("CbteFch").GetString().Should().Be("20261128");
        voucher.GetProperty("ImpTotal").GetDecimal().Should().Be(12100m);
        voucher.GetProperty("ImpNeto").GetDecimal().Should().Be(10000m);
        voucher.GetProperty("ImpIVA").GetDecimal().Should().Be(2100m);
        voucher.GetProperty("ImpOpEx").GetDecimal().Should().Be(0m);
        voucher.GetProperty("ImpTotConc").GetDecimal().Should().Be(0m);
        voucher.GetProperty("ImpTrib").GetDecimal().Should().Be(0m);
        voucher.GetProperty("MonId").GetString().Should().Be("PES");
        voucher.GetProperty("MonCotiz").GetDecimal().Should().Be(1m);
        voucher.TryGetProperty("FchServDesde", out _).Should().BeFalse();

        var iva = voucher.GetProperty("Iva");
        iva.GetArrayLength().Should().Be(1);
        iva[0].GetProperty("Id").GetInt32().Should().Be(5);
        iva[0].GetProperty("BaseImp").GetDecimal().Should().Be(10000m);
        iva[0].GetProperty("Importe").GetDecimal().Should().Be(2100m);
    }

    [Fact]
    public async Task SolicitarCaeAsync_FacturaBConDosAlicuotas_EnviaUnaFilaDeIvaPorAlicuota()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":7}""");
        var solicitud = Solicitud(
            TipoComprobanteFiscalEnum.FacturaB,
            renglones:
            [
                new RenglonGravable(TratamientoIvaEnum.Gravado21, 1210m),
                new RenglonGravable(TratamientoIvaEnum.Gravado10_5, 1105m)
            ]);

        // Act
        await NuevoCliente().SolicitarCaeAsync(solicitud);

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("CbteTipo").GetInt32().Should().Be(6);
        voucher.GetProperty("Iva").EnumerateArray().Select(f => f.GetProperty("Id").GetInt32()).Should().BeEquivalentTo([5, 4]);
    }

    [Fact]
    public async Task SolicitarCaeAsync_FacturaC_NoEnviaLaPropiedadIva()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":2}""");
        var solicitud = Solicitud(TipoComprobanteFiscalEnum.FacturaC, renglones: [new RenglonGravable(TratamientoIvaEnum.Gravado21, 500m)]);

        // Act
        await NuevoCliente().SolicitarCaeAsync(solicitud);

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("CbteTipo").GetInt32().Should().Be(11);
        voucher.TryGetProperty("Iva", out _).Should().BeFalse();
        voucher.GetProperty("ImpNeto").GetDecimal().Should().Be(500m);
        voucher.GetProperty("ImpIVA").GetDecimal().Should().Be(0m);
    }

    [Fact]
    public async Task SolicitarCaeAsync_SoloRenglonesExentos_EnviaImpOpExYNoLaPropiedadIva()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":3}""");
        var solicitud = Solicitud(TipoComprobanteFiscalEnum.FacturaB, renglones: [new RenglonGravable(TratamientoIvaEnum.Exento, 800m)]);

        // Act
        await NuevoCliente().SolicitarCaeAsync(solicitud);

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("ImpOpEx").GetDecimal().Should().Be(800m);
        voucher.GetProperty("ImpNeto").GetDecimal().Should().Be(0m);
        voucher.GetProperty("ImpIVA").GetDecimal().Should().Be(0m);
        voucher.TryGetProperty("Iva", out _).Should().BeFalse();
    }

    [Fact]
    public async Task SolicitarCaeAsync_ConServicios_UsaConcepto3ConFechasDeServicioIgualesALaDelComprobante()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":4}""");

        // Act
        await NuevoCliente().SolicitarCaeAsync(Solicitud(incluyeServicios: true));

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("Concepto").GetInt32().Should().Be(3);
        voucher.GetProperty("FchServDesde").GetString().Should().Be("20261128");
        voucher.GetProperty("FchServHasta").GetString().Should().Be("20261128");
        voucher.GetProperty("FchVtoPago").GetString().Should().Be("20261128");
    }

    [Fact]
    public async Task SolicitarCaeAsync_ConsumidorFinalAnonimo_EnviaDocTipo99DocNro0YCondicion5()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":5}""");

        // Act
        await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("DocTipo").GetInt32().Should().Be(99);
        voucher.GetProperty("DocNro").GetInt64().Should().Be(0);
        voucher.GetProperty("CondicionIVAReceptorId").GetInt32().Should().Be(5);
    }

    [Theory]
    [InlineData(CondicionIvaEnum.ConsumidorFinal, 5)]
    [InlineData(CondicionIvaEnum.ResponsableInscripto, 1)]
    [InlineData(CondicionIvaEnum.Monotributo, 6)]
    [InlineData(CondicionIvaEnum.Exento, 4)]
    public async Task SolicitarCaeAsync_CualquierCondicion_EnviaSiempreCondicionIVAReceptorId(CondicionIvaEnum condicion, int esperado)
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":1}""");
        var receptor = condicion == CondicionIvaEnum.ResponsableInscripto
            ? ReceptorFiscal.Desde(ClientesDePrueba.Crear(condicionIva: condicion))
            : ReceptorDePersona(TipoDocumentoEnum.Dni, "30123456", condicion);

        // Act
        await NuevoCliente().SolicitarCaeAsync(Solicitud(receptor: receptor));

        // Assert
        _manejador.UltimoPedido.RootElement.GetProperty("voucher").GetProperty("CondicionIVAReceptorId").GetInt32().Should().Be(esperado);
    }

    [Theory]
    [InlineData(TipoDocumentoEnum.Cuit, 80)]
    [InlineData(TipoDocumentoEnum.Cuil, 86)]
    [InlineData(TipoDocumentoEnum.Dni, 96)]
    [InlineData(TipoDocumentoEnum.Pasaporte, 94)]
    public async Task SolicitarCaeAsync_DocumentoNumerico_TraduceElDocTipo(TipoDocumentoEnum tipo, int esperado)
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":1}""");
        var numero = tipo is TipoDocumentoEnum.Cuit or TipoDocumentoEnum.Cuil ? "20123456786" : "30123456";
        var receptor = ReceptorDePersona(tipo, numero, CondicionIvaEnum.ConsumidorFinal);

        // Act
        await NuevoCliente().SolicitarCaeAsync(Solicitud(receptor: receptor));

        // Assert
        var voucher = _manejador.UltimoPedido.RootElement.GetProperty("voucher");
        voucher.GetProperty("DocTipo").GetInt32().Should().Be(esperado);
    }

    [Fact]
    public async Task SolicitarCaeAsync_PasaporteAlfanumerico_RetornaRechazadoSinLlamarAlSidecar()
    {
        // Arrange
        var receptor = ReceptorDePersona(TipoDocumentoEnum.Pasaporte, "AAB123456", CondicionIvaEnum.ConsumidorFinal);

        // Act
        var respuesta = await NuevoCliente().SolicitarCaeAsync(Solicitud(receptor: receptor));

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.Rechazado);
        respuesta.Motivo.Should().Contain("pasaporte");
        _manejador.Llamadas.Should().Be(0);
    }

    [Fact]
    public async Task ObtenerUltimoAutorizadoAsync_Success_RetornaElNumero()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"numero":40}""");

        // Act
        var resultado = await NuevoCliente().ObtenerUltimoAutorizadoAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB);

        // Assert
        resultado.Exitoso.Should().BeTrue();
        resultado.Numero.Should().Be(40);
        _manejador.UltimaRuta.Should().Be("/v1/ultimo-autorizado");
        var raiz = _manejador.UltimoPedido.RootElement;
        raiz.GetProperty("ptoVta").GetInt32().Should().Be(3);
        raiz.GetProperty("cbteTipo").GetInt32().Should().Be(6);
        raiz.GetProperty("production").ValueKind.Should().Be(JsonValueKind.False);
    }

    [Fact]
    public async Task ObtenerUltimoAutorizadoAsync_Error500_RetornaNoExitosoConMotivo()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.InternalServerError, """{"success":false,"error":"WSAA caído","resultadoCierto":false}""");

        // Act
        var resultado = await NuevoCliente().ObtenerUltimoAutorizadoAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB);

        // Assert
        resultado.Exitoso.Should().BeFalse();
        resultado.Numero.Should().BeNull();
        resultado.Motivo.Should().Be("WSAA caído");
    }

    [Fact]
    public async Task ObtenerUltimoAutorizadoAsync_SidecarCaido_RetornaNoExitoso()
    {
        // Arrange
        _manejador.Lanzar(new HttpRequestException("rechazada", new SocketException((int)SocketError.ConnectionRefused)));

        // Act
        var resultado = await NuevoCliente().ObtenerUltimoAutorizadoAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB);

        // Assert
        resultado.Exitoso.Should().BeFalse();
        resultado.Motivo.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_Existe_TraduceLosDatosDeVuelta()
    {
        // Arrange
        _manejador.Responder(
            HttpStatusCode.OK,
            """{"success":true,"existe":true,"ultimo":41,"comprobante":{"cae":"74123456789012","caeVencimiento":"20261208","resultado":"A","impTotal":12100.5,"docTipo":80,"docNro":30711111116,"cbteFch":"20261128"}}""");

        // Act
        var resultado = await NuevoCliente().ConsultarComprobanteAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaA, 41);

        // Assert
        resultado.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.Existe);
        resultado.Cae.Should().Be("74123456789012");
        resultado.FechaVtoCae.Should().Be(new DateOnly(2026, 12, 8));
        resultado.FechaComprobante.Should().Be(new DateOnly(2026, 11, 28));
        resultado.ImporteTotal.Should().Be(12100.5m);
        resultado.TipoDocumentoReceptor.Should().Be(TipoDocumentoEnum.Cuit);
        resultado.NumeroDocumentoReceptor.Should().Be("30711111116");
        _manejador.UltimaRuta.Should().Be("/v1/consultar-comprobante");
        _manejador.UltimoPedido.RootElement.GetProperty("numero").GetInt32().Should().Be(41);
    }

    [Theory]
    [InlineData(86, TipoDocumentoEnum.Cuil)]
    [InlineData(96, TipoDocumentoEnum.Dni)]
    [InlineData(94, TipoDocumentoEnum.Pasaporte)]
    public async Task ConsultarComprobanteAsync_DocTipoConocido_SeTraduceAlEnum(int docTipo, TipoDocumentoEnum esperado)
    {
        // Arrange
        _manejador.Responder(
            HttpStatusCode.OK,
            """{"success":true,"existe":true,"comprobante":{"cae":"74123456789012","caeVencimiento":"20261208","impTotal":100,"docTipo":DOCTIPO,"docNro":"30123456","cbteFch":"20261128"}}"""
                .Replace("DOCTIPO", docTipo.ToString(CultureInfo.InvariantCulture)));

        // Act
        var resultado = await NuevoCliente().ConsultarComprobanteAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB, 1);

        // Assert
        resultado.TipoDocumentoReceptor.Should().Be(esperado);
        resultado.NumeroDocumentoReceptor.Should().Be("30123456");
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_ConsumidorFinalSinIdentificar_DevuelveDocumentoNulo()
    {
        // Arrange
        _manejador.Responder(
            HttpStatusCode.OK,
            """{"success":true,"existe":true,"comprobante":{"cae":"74123456789012","caeVencimiento":"20261208","impTotal":100,"docTipo":99,"docNro":0,"cbteFch":"20261128"}}""");

        // Act
        var resultado = await NuevoCliente().ConsultarComprobanteAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB, 1);

        // Assert
        resultado.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.Existe);
        resultado.TipoDocumentoReceptor.Should().BeNull();
        resultado.NumeroDocumentoReceptor.Should().BeNull();
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_ExisteFalso_RetornaNoExiste()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"existe":false,"ultimo":40}""");

        // Act
        var resultado = await NuevoCliente().ConsultarComprobanteAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB, 41);

        // Assert
        resultado.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.NoExiste);
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_Error500_RetornaIndeterminado()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.InternalServerError, """{"success":false,"error":"sin datos","resultadoCierto":false}""");

        // Act
        var resultado = await NuevoCliente().ConsultarComprobanteAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB, 41);

        // Assert
        resultado.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.Indeterminado);
        resultado.Motivo.Should().Be("sin datos");
    }

    [Fact]
    public async Task ConsultarComprobanteAsync_Timeout_RetornaIndeterminado()
    {
        // Arrange
        _manejador.Lanzar(new TaskCanceledException("timeout", new TimeoutException()));

        // Act
        var resultado = await NuevoCliente().ConsultarComprobanteAsync(Cuit, 3, TipoComprobanteFiscalEnum.FacturaB, 41);

        // Assert
        resultado.Resultado.Should().Be(ResultadoConsultaComprobanteEnum.Indeterminado);
    }

    [Fact]
    public async Task VerificarSaludAsync_Responde200_RetornaVerdadero()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, """{"status":"UP"}""");

        // Act
        var sano = await NuevoCliente().VerificarSaludAsync();

        // Assert
        sano.Should().BeTrue();
        _manejador.UltimaRuta.Should().Be("/health");
    }

    [Fact]
    public async Task VerificarSaludAsync_SidecarCaido_RetornaFalso()
    {
        // Arrange
        _manejador.Lanzar(new HttpRequestException("rechazada", new SocketException((int)SocketError.ConnectionRefused)));

        // Act
        var sano = await NuevoCliente().VerificarSaludAsync();

        // Assert
        sano.Should().BeFalse();
    }

    [Fact]
    public async Task VerificarSaludAsync_Responde503_RetornaFalso()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.ServiceUnavailable, string.Empty);

        // Act
        var sano = await NuevoCliente().VerificarSaludAsync();

        // Assert
        sano.Should().BeFalse();
    }

    [Fact]
    public async Task ArcaClient_FallaDeTransporte_PideVerificacion()
    {
        // Arrange
        var supervisor = Substitute.For<ISupervisorSidecar>();
        _manejador.Lanzar(new HttpRequestException("rechazada", new SocketException((int)SocketError.ConnectionRefused)));
        var cliente = NuevoCliente(supervisor: supervisor);

        // Act
        var respuesta = await cliente.SolicitarCaeAsync(Solicitud());

        // Assert
        respuesta.Resultado.Should().Be(ResultadoSolicitudFiscalEnum.NoEnviado, "el resultado devuelto no cambia (FE-11, RF-17)");
        supervisor.Received(1).SolicitarVerificacion();
    }

    [Fact]
    public async Task ArcaClient_RespuestaNormal_NoPideVerificacion()
    {
        // Arrange
        var supervisor = Substitute.For<ISupervisorSidecar>();
        _manejador.Responder(HttpStatusCode.OK, """{"success":true,"cae":"74123456789012","caeVencimiento":"20261208","numeroComprobante":41,"resultadoCierto":true}""");

        // Act
        await NuevoCliente(supervisor: supervisor).SolicitarCaeAsync(Solicitud(numero: 41));

        // Assert
        supervisor.DidNotReceive().SolicitarVerificacion();
    }

    [Fact]
    public async Task VerificarSaludAsync_SidecarCaido_NoPideVerificacion()
    {
        // Arrange: el supervisor consulta /health; si cada falla lo despertara a sí mismo, entraría en un ciclo.
        var supervisor = Substitute.For<ISupervisorSidecar>();
        _manejador.Lanzar(new HttpRequestException("rechazada", new SocketException((int)SocketError.ConnectionRefused)));

        // Act
        await NuevoCliente(supervisor: supervisor).VerificarSaludAsync();

        // Assert
        supervisor.DidNotReceive().SolicitarVerificacion();
    }

    [Fact]
    public async Task ArcaClient_SinSupervisor_NoFallaAnteFallaDeTransporte()
    {
        // Arrange
        _manejador.Lanzar(new HttpRequestException("rechazada", new SocketException((int)SocketError.ConnectionRefused)));

        // Act
        var accion = async () => await NuevoCliente().SolicitarCaeAsync(Solicitud());

        // Assert
        await accion.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ConsultarPadronAsync_PedidoValido_EnviaElCuerpoAV1PadronConProductionBooleano()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, FixturePadron("padron-responsable-inscripto.json"));

        // Act
        await NuevoCliente(new ArcaOptions { Produccion = true, RutaCertificado = "cert.crt", RutaClavePrivada = "clave.key" })
            .ConsultarPadronAsync(Cuit, "30712345671");

        // Assert
        var raiz = _manejador.UltimoPedido.RootElement;
        _manejador.UltimaRuta.Should().Be("/v1/padron");
        raiz.GetProperty("cuit").GetString().Should().Be(Cuit);
        raiz.GetProperty("cuitConsultado").GetString().Should().Be("30712345671");
        raiz.GetProperty("cert").GetString().Should().Be("cert.crt");
        raiz.GetProperty("key").GetString().Should().Be("clave.key");
        raiz.GetProperty("production").ValueKind.Should().Be(JsonValueKind.True);
    }

    [Fact]
    public async Task ConsultarPadronAsync_ResponsableInscripto_RetornaEncontradoConLosDatosTraducidos()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, FixturePadron("padron-responsable-inscripto.json"));

        // Act
        var resultado = await NuevoCliente().ConsultarPadronAsync(Cuit, "30712345671");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.Encontrado);
        resultado.Datos.Should().NotBeNull();
        resultado.Datos!.RazonSocialONombre.Should().Be("LIBRERIA EJEMPLO SRL");
        resultado.Datos.CondicionIva.Should().Be(CondicionIvaEnum.ResponsableInscripto);
        resultado.Datos.DomicilioFiscal.Should().Be("SAN MARTIN 456, CORDOBA, CORDOBA");
        resultado.Datos.ClaveActiva.Should().BeTrue();
        resultado.Advertencias.Should().BeEmpty();
    }

    [Fact]
    public async Task ConsultarPadronAsync_Monotributista_RetornaMonotributoYNombreDePersonaFisica()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, FixturePadron("padron-monotributo.json"));

        // Act
        var resultado = await NuevoCliente().ConsultarPadronAsync(Cuit, "20123456786");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.Encontrado);
        resultado.Datos!.CondicionIva.Should().Be(CondicionIvaEnum.Monotributo);
        resultado.Datos.RazonSocialONombre.Should().Be("PEREZ GOMEZ, MARIA LAURA");
    }

    [Fact]
    public async Task ConsultarPadronAsync_NoEncontrado_RetornaNoEncontradoConElMotivoDelSidecar()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, FixturePadron("padron-no-encontrado.json"));

        // Act
        var resultado = await NuevoCliente().ConsultarPadronAsync(Cuit, "27239676931");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoEncontrado);
        resultado.Datos.Should().BeNull();
        resultado.Motivo.Should().Be("ARCA no informa datos para el CUIT consultado.");
    }

    [Fact]
    public async Task ConsultarPadronAsync_Error500ConMensaje_RetornaNoDisponibleConElMensajeDelCuerpo()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.InternalServerError, """{"success":false,"error":"El certificado no está autorizado para el servicio","resultadoCierto":false}""");

        // Act
        var resultado = await NuevoCliente().ConsultarPadronAsync(Cuit, "30712345671");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
        resultado.Motivo.Should().Be("El certificado no está autorizado para el servicio");
    }

    [Fact]
    public async Task ConsultarPadronAsync_RespuestaIlegible_RetornaNoDisponibleConMensajeGenerico()
    {
        // Arrange
        _manejador.Responder(HttpStatusCode.OK, "<html>no es json</html>");

        // Act
        var resultado = await NuevoCliente().ConsultarPadronAsync(Cuit, "30712345671");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
        resultado.Motivo.Should().Be("No se pudo consultar ARCA. Podés cargar los datos a mano.");
    }

    [Fact]
    public async Task ConsultarPadronAsync_TimeoutDelHttpClient_RetornaNoDisponible()
    {
        // Arrange
        _manejador.Lanzar(new TaskCanceledException("timeout", new TimeoutException()));

        // Act
        var resultado = await NuevoCliente().ConsultarPadronAsync(Cuit, "30712345671");

        // Assert
        resultado.Estado.Should().Be(EstadoConsultaPadronEnum.NoDisponible);
        resultado.Motivo.Should().Be("No se pudo consultar ARCA. Podés cargar los datos a mano.");
    }

    [Fact]
    public async Task ConsultarPadronAsync_CancelaElLlamador_PropagaOperationCanceledException()
    {
        // Arrange
        _manejador.Lanzar(new TaskCanceledException("cancelada"));
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        // Act
        var accion = () => NuevoCliente().ConsultarPadronAsync(Cuit, "30712345671", cancelacion.Token);

        // Assert
        await accion.Should().ThrowAsync<OperationCanceledException>();
    }

    private static string FixturePadron(string archivo)
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Padron", archivo));
    }

    private ArcaClient NuevoCliente(ArcaOptions? opciones = null, ISupervisorSidecar? supervisor = null)
    {
        var httpClient = new HttpClient(_manejador) { BaseAddress = new Uri("http://127.0.0.1:8085/") };
        return new ArcaClient(httpClient, Options.Create(opciones ?? new ArcaOptions()), NullLogger<ArcaClient>.Instance, supervisor);
    }

    private static ReceptorFiscal ReceptorDePersona(TipoDocumentoEnum tipo, string numero, CondicionIvaEnum condicion)
    {
        return ReceptorFiscal.Desde(Cliente.Crear("Ana Perez", tipo, numero, condicion));
    }

    private static SolicitudCaeDto Solicitud(
        TipoComprobanteFiscalEnum tipo = TipoComprobanteFiscalEnum.FacturaB,
        int numero = 1,
        ReceptorFiscal? receptor = null,
        bool incluyeServicios = false,
        IReadOnlyList<RenglonGravable>? renglones = null)
    {
        return new SolicitudCaeDto
        {
            CuitEmisor = Cuit,
            TipoComprobante = tipo,
            PuntoVenta = 3,
            Numero = numero,
            FechaComprobante = Fecha,
            IncluyeServicios = incluyeServicios,
            Receptor = receptor ?? ReceptorFiscal.ConsumidorFinalAnonimo(),
            Desglose = DesgloseIva.Calcular(renglones ?? [new RenglonGravable(TratamientoIvaEnum.Gravado21, 1210m)], 0m, tipo)
        };
    }

    /// <summary>Manejador HTTP que registra el último pedido y responde con lo configurado o lanza la excepción pedida.</summary>
    private sealed class ManejadorFalso : HttpMessageHandler
    {
        private HttpStatusCode _estado = HttpStatusCode.OK;
        private string _cuerpo = "{}";
        private Exception? _excepcion;

        public int Llamadas { get; private set; }

        public string UltimaRuta { get; private set; } = string.Empty;

        public JsonDocument UltimoPedido { get; private set; } = JsonDocument.Parse("{}");

        public void Responder(HttpStatusCode estado, string cuerpo)
        {
            _estado = estado;
            _cuerpo = cuerpo;
            _excepcion = null;
        }

        public void Lanzar(Exception excepcion)
        {
            _excepcion = excepcion;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UltimoPedido.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Llamadas++;
            UltimaRuta = request.RequestUri!.AbsolutePath;

            if (request.Content is not null)
            {
                UltimoPedido = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            if (_excepcion is not null)
            {
                throw _excepcion;
            }

            return new HttpResponseMessage(_estado)
            {
                Content = new StringContent(_cuerpo, Encoding.UTF8, "application/json")
            };
        }
    }
}
