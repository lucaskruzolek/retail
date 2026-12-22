using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Cliente HTTP del sidecar fiscal (IS-03, FE-01) y capa anticorrupción hacia ARCA: es el único lugar que conoce el
/// vocabulario de ARCA (<c>CbteTipo</c>, <c>DocTipo</c>, <c>CondicionIVAReceptorId</c>, <c>AlicIva</c>, concepto;
/// FE-27, FE-28). Interpreta cada respuesta distinguiendo lo cierto de lo incierto (FE-14, sección 6.2 del plan) y no
/// lanza por fallas de red: solo propaga la cancelación del <see cref="CancellationToken"/> del llamador.
/// </summary>
public partial class ArcaClient : IArcaClient
{
    private const int ConceptoProductos = 1;
    private const int ConceptoProductosYServicios = 3;

    private const string CodigoNumeroOcupado = "10016";
    private const string FormatoFecha = "yyyyMMdd";

    private static readonly JsonSerializerOptions OpcionesJson = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly ArcaOptions _options;
    private readonly ILogger<ArcaClient> _logger;
    private readonly ISupervisorSidecar? _supervisor;

    /// <param name="supervisor">
    /// Opcional (FE-42): solo la aplicación de escritorio supervisa el sidecar. Sin él, una falla de transporte
    /// solo se registra.
    /// </param>
    public ArcaClient(
        HttpClient httpClient,
        IOptions<ArcaOptions> options,
        ILogger<ArcaClient> logger,
        ISupervisorSidecar? supervisor = null)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
        _supervisor = supervisor;
    }

    public async Task<bool> VerificarSaludAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var respuesta = await _httpClient.GetAsync("health", cancellationToken);
            return respuesta.StatusCode == HttpStatusCode.OK;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogSidecarNoDisponible(_logger, ex);
            return false;
        }
    }

    public async Task<ResultadoUltimoAutorizadoDto> ObtenerUltimoAutorizadoAsync(
        string cuitEmisor,
        int puntoVenta,
        TipoComprobanteFiscalEnum tipo,
        CancellationToken cancellationToken = default)
    {
        var pedido = new PedidoTalonario
        {
            Cuit = cuitEmisor,
            Cert = _options.RutaCertificado,
            Key = _options.RutaClavePrivada,
            Production = _options.Produccion,
            PtoVta = puntoVenta,
            CbteTipo = CodigosArca.TipoComprobante(tipo)
        };

        try
        {
            var (estado, cuerpo) = await PostAsync<RespuestaUltimoAutorizado>("v1/ultimo-autorizado", pedido, cancellationToken);

            if (estado == HttpStatusCode.OK && cuerpo is { Success: true, Numero: >= 0 })
            {
                return new ResultadoUltimoAutorizadoDto { Exitoso = true, Numero = cuerpo.Numero };
            }

            LogRespuestaNoExitosa(_logger, "ultimo-autorizado", (int)estado);
            return new ResultadoUltimoAutorizadoDto
            {
                Exitoso = false,
                Motivo = cuerpo?.Error ?? $"El sidecar respondió {(int)estado} sin informar el último número autorizado."
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogErrorDeTransporte(_logger, "ultimo-autorizado", ex);
            _supervisor?.SolicitarVerificacion();
            return new ResultadoUltimoAutorizadoDto { Exitoso = false, Motivo = MotivoDeTransporte(ex) };
        }
    }

    public async Task<RespuestaCaeDto> SolicitarCaeAsync(SolicitudCaeDto solicitud, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        if (!CodigosArca.TryDocumento(solicitud.Receptor, out var docTipo, out var docNro))
        {
            // ARCA solo admite números en DocNro: un pasaporte alfanumérico no se puede informar. Es un rechazo cierto
            // porque nunca se llamó al sidecar; el cajero debe corregir el documento del cliente (FE-17).
            return new RespuestaCaeDto
            {
                Resultado = ResultadoSolicitudFiscalEnum.Rechazado,
                Motivo = "El documento del receptor no se puede informar a ARCA: solo admite números " +
                    "(un pasaporte alfanumérico no es válido para facturar)."
            };
        }

        var pedido = new PedidoFacturar
        {
            Cuit = solicitud.CuitEmisor,
            Cert = _options.RutaCertificado,
            Key = _options.RutaClavePrivada,
            Production = _options.Produccion,
            Voucher = ArmarVoucher(solicitud, docTipo, docNro)
        };

        LogSolicitandoCae(_logger, solicitud.TipoComprobante, solicitud.PuntoVenta, solicitud.Numero);

        try
        {
            var (estado, cuerpo) = await PostAsync<RespuestaFacturar>("v1/facturar", pedido, cancellationToken);
            var respuesta = InterpretarFacturacion(estado, cuerpo);
            LogResultadoSolicitud(_logger, respuesta.Resultado, solicitud.PuntoVenta, solicitud.Numero);
            return respuesta;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Sin conexión: el sidecar no escucha y es seguro que nada se emitió. Cualquier otra falla (timeout, red,
            // protocolo) no permite saber si ARCA llegó a autorizar: queda incierto y se concilia.
            LogErrorDeTransporte(_logger, "facturar", ex);
            _supervisor?.SolicitarVerificacion();
            return new RespuestaCaeDto
            {
                Resultado = EsConexionRechazada(ex)
                    ? ResultadoSolicitudFiscalEnum.NoEnviado
                    : ResultadoSolicitudFiscalEnum.Incierto,
                Motivo = MotivoDeTransporte(ex)
            };
        }
    }

    public async Task<ResultadoConsultaComprobanteDto> ConsultarComprobanteAsync(
        string cuitEmisor,
        int puntoVenta,
        TipoComprobanteFiscalEnum tipo,
        int numero,
        CancellationToken cancellationToken = default)
    {
        var pedido = new PedidoConsulta
        {
            Cuit = cuitEmisor,
            Cert = _options.RutaCertificado,
            Key = _options.RutaClavePrivada,
            Production = _options.Produccion,
            PtoVta = puntoVenta,
            CbteTipo = CodigosArca.TipoComprobante(tipo),
            Numero = numero
        };

        try
        {
            var (estado, cuerpo) = await PostAsync<RespuestaConsulta>("v1/consultar-comprobante", pedido, cancellationToken);

            if (estado == HttpStatusCode.OK && cuerpo is { Success: true, Existe: false })
            {
                return new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.NoExiste };
            }

            if (estado == HttpStatusCode.OK && cuerpo is { Success: true, Existe: true, Comprobante: { } comprobante })
            {
                return new ResultadoConsultaComprobanteDto
                {
                    Resultado = ResultadoConsultaComprobanteEnum.Existe,
                    Cae = TextoDe(comprobante.Cae),
                    FechaVtoCae = FechaDe(comprobante.CaeVencimiento),
                    FechaComprobante = FechaDe(comprobante.CbteFch),
                    ImporteTotal = DecimalDe(comprobante.ImpTotal),
                    TipoDocumentoReceptor = CodigosArca.TipoDocumentoDeVuelta(EnteroDe(comprobante.DocTipo)),
                    NumeroDocumentoReceptor = NumeroDocumentoDeVuelta(comprobante.DocNro)
                };
            }

            LogRespuestaNoExitosa(_logger, "consultar-comprobante", (int)estado);
            return new ResultadoConsultaComprobanteDto
            {
                Resultado = ResultadoConsultaComprobanteEnum.Indeterminado,
                Motivo = cuerpo?.Error ?? $"El sidecar respondió {(int)estado} sin un resultado concluyente."
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogErrorDeTransporte(_logger, "consultar-comprobante", ex);
            _supervisor?.SolicitarVerificacion();
            return new ResultadoConsultaComprobanteDto
            {
                Resultado = ResultadoConsultaComprobanteEnum.Indeterminado,
                Motivo = MotivoDeTransporte(ex)
            };
        }
    }

    public async Task<ResultadoConsultaPadronDto> ConsultarPadronAsync(
        string cuitEmisor,
        string cuitConsultado,
        CancellationToken cancellationToken = default)
    {
        var pedido = new PedidoPadron
        {
            Cuit = cuitEmisor,
            Cert = _options.RutaCertificado,
            Key = _options.RutaClavePrivada,
            Production = _options.Produccion,
            CuitConsultado = cuitConsultado
        };

        try
        {
            var (estado, cuerpo) = await PostAsync<RespuestaPadron>("v1/padron", pedido, cancellationToken);

            if (estado == HttpStatusCode.OK && cuerpo is { Success: true, Encontrado: true, Contribuyente: { } contribuyente })
            {
                var (datos, advertencias) = TraductorPadronArca.Traducir(contribuyente);
                return new ResultadoConsultaPadronDto
                {
                    Estado = EstadoConsultaPadronEnum.Encontrado,
                    Datos = datos,
                    Advertencias = advertencias
                };
            }

            if (estado == HttpStatusCode.OK && cuerpo is { Success: true, Encontrado: false })
            {
                return new ResultadoConsultaPadronDto
                {
                    Estado = EstadoConsultaPadronEnum.NoEncontrado,
                    Motivo = cuerpo.Motivo ?? "ARCA no informa datos para el CUIT consultado."
                };
            }

            LogRespuestaNoExitosa(_logger, "padron", (int)estado);
            return PadronNoDisponible(cuerpo?.Error);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogErrorDeTransporte(_logger, "padron", ex);
            _supervisor?.SolicitarVerificacion();
            return PadronNoDisponible(null);
        }
    }

    private static ResultadoConsultaPadronDto PadronNoDisponible(string? motivo)
    {
        return new ResultadoConsultaPadronDto
        {
            Estado = EstadoConsultaPadronEnum.NoDisponible,
            Motivo = string.IsNullOrWhiteSpace(motivo) ? "No se pudo consultar ARCA. Podés cargar los datos a mano." : motivo
        };
    }

    /// <summary>Tabla de interpretación de <c>/v1/facturar</c> (sección 6.2 del plan).</summary>
    private static RespuestaCaeDto InterpretarFacturacion(HttpStatusCode estado, RespuestaFacturar? cuerpo)
    {
        if (cuerpo is null)
        {
            return Incierto($"El sidecar respondió {(int)estado} con un cuerpo ilegible.");
        }

        if (estado == HttpStatusCode.OK)
        {
            if (cuerpo.Success != true || string.IsNullOrWhiteSpace(cuerpo.Cae))
            {
                return Incierto(cuerpo.Error ?? "El sidecar respondió 200 sin un CAE.");
            }

            var vencimiento = FechaDe(cuerpo.CaeVencimiento);
            if (vencimiento is null)
            {
                // Hay CAE pero no se puede registrar sin su vencimiento: se concilia para recuperar los datos.
                return Incierto("ARCA otorgó un CAE pero el sidecar no informó un vencimiento válido.");
            }

            return new RespuestaCaeDto
            {
                Resultado = ResultadoSolicitudFiscalEnum.Autorizado,
                Cae = cuerpo.Cae,
                FechaVtoCae = vencimiento,
                NumeroComprobante = cuerpo.NumeroComprobante
            };
        }

        if (estado == HttpStatusCode.BadRequest && cuerpo.ResultadoCierto == true)
        {
            IReadOnlyList<string> codigos = cuerpo.Codes ?? (cuerpo.Code is null ? [] : [cuerpo.Code]);

            return new RespuestaCaeDto
            {
                Resultado = codigos.Contains(CodigoNumeroOcupado)
                    ? ResultadoSolicitudFiscalEnum.NumeroOcupado
                    : ResultadoSolicitudFiscalEnum.Rechazado,
                Motivo = cuerpo.Error ?? "ARCA rechazó el comprobante sin detalles.",
                Codigos = codigos
            };
        }

        return Incierto(cuerpo.Error ?? $"El sidecar respondió {(int)estado} sin certeza del resultado.");
    }

    private static RespuestaCaeDto Incierto(string motivo)
    {
        return new RespuestaCaeDto { Resultado = ResultadoSolicitudFiscalEnum.Incierto, Motivo = motivo };
    }

    private async Task<(HttpStatusCode Estado, T? Cuerpo)> PostAsync<T>(
        string ruta,
        object pedido,
        CancellationToken cancellationToken)
        where T : class
    {
        using var contenido = JsonContent.Create(pedido, pedido.GetType(), options: OpcionesJson);
        using var respuesta = await _httpClient.PostAsync(ruta, contenido, cancellationToken);
        var texto = await respuesta.Content.ReadAsStringAsync(cancellationToken);

        try
        {
            return (respuesta.StatusCode, JsonSerializer.Deserialize<T>(texto, OpcionesJson));
        }
        catch (JsonException)
        {
            return (respuesta.StatusCode, null);
        }
    }

    private static VoucherArca ArmarVoucher(SolicitudCaeDto solicitud, int docTipo, long docNro)
    {
        var desglose = solicitud.Desglose;
        var fecha = solicitud.FechaComprobante.ToString(FormatoFecha, CultureInfo.InvariantCulture);

        return new VoucherArca
        {
            CbteTipo = CodigosArca.TipoComprobante(solicitud.TipoComprobante),
            PtoVta = solicitud.PuntoVenta,
            Concepto = solicitud.IncluyeServicios ? ConceptoProductosYServicios : ConceptoProductos,
            DocTipo = docTipo,
            DocNro = docNro,
            CondicionIVAReceptorId = CodigosArca.CondicionIvaReceptor(solicitud.Receptor.CondicionIva),
            CbteDesde = solicitud.Numero,
            CbteHasta = solicitud.Numero,
            CbteFch = fecha,
            FchServDesde = solicitud.IncluyeServicios ? fecha : null,
            FchServHasta = solicitud.IncluyeServicios ? fecha : null,
            FchVtoPago = solicitud.IncluyeServicios ? fecha : null,
            ImpTotal = desglose.ImporteTotal,
            ImpTotConc = 0m,
            ImpNeto = desglose.ImporteNetoGravado,
            ImpOpEx = desglose.ImporteExento,
            ImpIVA = desglose.ImporteIva,
            ImpTrib = 0m,
            MonId = "PES",
            MonCotiz = 1m,
            // Sin alícuotas (Factura C o solo exentos) la propiedad no se envía. Una alícuota con base cero (líneas
            // descontadas al 100 %) no se informa: no aporta a ningún total.
            Iva = desglose.Alicuotas.All(a => a.BaseImponible == 0m)
                ? null
                : desglose.Alicuotas.Where(a => a.BaseImponible > 0m).Select(a => new AlicuotaArca
                {
                    Id = CodigosArca.Alicuota(a.Tratamiento),
                    BaseImp = a.BaseImponible,
                    Importe = a.Importe
                }).ToList()
        };
    }

    private static string? NumeroDocumentoDeVuelta(JsonElement? docNro)
    {
        var texto = TextoDe(docNro);
        return texto is null || texto.Trim('0').Length == 0 ? null : texto;
    }

    private static string? TextoDe(JsonElement? valor)
    {
        return valor?.ValueKind switch
        {
            JsonValueKind.String => valor.Value.GetString(),
            JsonValueKind.Number => valor.Value.GetRawText(),
            _ => null
        };
    }

    private static int? EnteroDe(JsonElement? valor)
    {
        return int.TryParse(TextoDe(valor), NumberStyles.Integer, CultureInfo.InvariantCulture, out var entero) ? entero : null;
    }

    private static decimal? DecimalDe(JsonElement? valor)
    {
        return decimal.TryParse(TextoDe(valor), NumberStyles.Number, CultureInfo.InvariantCulture, out var importe) ? importe : null;
    }

    private static DateOnly? FechaDe(JsonElement? valor)
    {
        return FechaDe(TextoDe(valor));
    }

    private static DateOnly? FechaDe(string? texto)
    {
        return DateOnly.TryParseExact(texto, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha)
            ? fecha
            : null;
    }

    /// <summary>Conexión rechazada: nadie escucha en el puerto del sidecar, así que la solicitud nunca salió.</summary>
    private static bool EsConexionRechazada(Exception excepcion)
    {
        if (excepcion is not HttpRequestException)
        {
            return false;
        }

        for (Exception? actual = excepcion; actual is not null; actual = actual.InnerException)
        {
            if (actual is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
            {
                return true;
            }
        }

        return false;
    }

    private static string MotivoDeTransporte(Exception excepcion)
    {
        return excepcion switch
        {
            OperationCanceledException => "El sidecar fiscal no respondió a tiempo.",
            HttpRequestException when EsConexionRechazada(excepcion) => "No se pudo conectar con el sidecar fiscal.",
            HttpRequestException => "Falló la comunicación con el sidecar fiscal.",
            _ => "Falló la comunicación con el sidecar fiscal por un error inesperado."
        };
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "ArcaClient: solicitando CAE ({Tipo}, punto de venta {PuntoVenta}, número {Numero})")]
    private static partial void LogSolicitandoCae(ILogger logger, TipoComprobanteFiscalEnum tipo, int puntoVenta, int numero);

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "ArcaClient: resultado de la solicitud {Resultado} (punto de venta {PuntoVenta}, número {Numero})")]
    private static partial void LogResultadoSolicitud(ILogger logger, ResultadoSolicitudFiscalEnum resultado, int puntoVenta, int numero);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "ArcaClient: el sidecar respondió {StatusCode} en {Operacion}")]
    private static partial void LogRespuestaNoExitosa(ILogger logger, string operacion, int statusCode);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "ArcaClient: falla de transporte hacia el sidecar en {Operacion}")]
    private static partial void LogErrorDeTransporte(ILogger logger, string operacion, Exception ex);

    [LoggerMessage(EventId = 5, Level = LogLevel.Debug, Message = "ArcaClient: el sidecar fiscal no está disponible")]
    private static partial void LogSidecarNoDisponible(ILogger logger, Exception ex);

    // Tipos de transporte: reflejan 1 a 1 el JSON del sidecar y no salen de esta capa.

    private sealed record PedidoTalonario
    {
        [JsonPropertyName("cuit")]
        public required string Cuit { get; init; }

        [JsonPropertyName("cert")]
        public required string Cert { get; init; }

        [JsonPropertyName("key")]
        public required string Key { get; init; }

        // Booleano JSON: el sidecar hace !!production, así que un string "false" se leería como verdadero.
        [JsonPropertyName("production")]
        public required bool Production { get; init; }

        [JsonPropertyName("ptoVta")]
        public required int PtoVta { get; init; }

        [JsonPropertyName("cbteTipo")]
        public required int CbteTipo { get; init; }
    }

    private sealed record PedidoConsulta
    {
        [JsonPropertyName("cuit")]
        public required string Cuit { get; init; }

        [JsonPropertyName("cert")]
        public required string Cert { get; init; }

        [JsonPropertyName("key")]
        public required string Key { get; init; }

        [JsonPropertyName("production")]
        public required bool Production { get; init; }

        [JsonPropertyName("ptoVta")]
        public required int PtoVta { get; init; }

        [JsonPropertyName("cbteTipo")]
        public required int CbteTipo { get; init; }

        [JsonPropertyName("numero")]
        public required int Numero { get; init; }
    }

    private sealed record PedidoPadron
    {
        [JsonPropertyName("cuit")]
        public required string Cuit { get; init; }

        [JsonPropertyName("cert")]
        public required string Cert { get; init; }

        [JsonPropertyName("key")]
        public required string Key { get; init; }

        [JsonPropertyName("production")]
        public required bool Production { get; init; }

        [JsonPropertyName("cuitConsultado")]
        public required string CuitConsultado { get; init; }
    }

    private sealed record PedidoFacturar
    {
        [JsonPropertyName("cuit")]
        public required string Cuit { get; init; }

        [JsonPropertyName("cert")]
        public required string Cert { get; init; }

        [JsonPropertyName("key")]
        public required string Key { get; init; }

        [JsonPropertyName("production")]
        public required bool Production { get; init; }

        [JsonPropertyName("voucher")]
        public required VoucherArca Voucher { get; init; }
    }

    // Los nombres de las propiedades son los del contrato de ARCA (se serializan tal cual).
    private sealed record VoucherArca
    {
        public required int CbteTipo { get; init; }

        public required int PtoVta { get; init; }

        public required int Concepto { get; init; }

        public required int DocTipo { get; init; }

        public required long DocNro { get; init; }

        public required int CondicionIVAReceptorId { get; init; }

        public required int CbteDesde { get; init; }

        public required int CbteHasta { get; init; }

        public required string CbteFch { get; init; }

        public string? FchServDesde { get; init; }

        public string? FchServHasta { get; init; }

        public string? FchVtoPago { get; init; }

        public required decimal ImpTotal { get; init; }

        public required decimal ImpTotConc { get; init; }

        public required decimal ImpNeto { get; init; }

        public required decimal ImpOpEx { get; init; }

        public required decimal ImpIVA { get; init; }

        public required decimal ImpTrib { get; init; }

        public required string MonId { get; init; }

        public required decimal MonCotiz { get; init; }

        public IReadOnlyList<AlicuotaArca>? Iva { get; init; }
    }

    private sealed record AlicuotaArca
    {
        public required int Id { get; init; }

        public required decimal BaseImp { get; init; }

        public required decimal Importe { get; init; }
    }

    private sealed class RespuestaFacturar
    {
        public bool? Success { get; set; }

        public string? Cae { get; set; }

        public string? CaeVencimiento { get; set; }

        public int? NumeroComprobante { get; set; }

        public bool? ResultadoCierto { get; set; }

        public string? Error { get; set; }

        public string? Code { get; set; }

        public List<string>? Codes { get; set; }
    }

    private sealed class RespuestaUltimoAutorizado
    {
        public bool? Success { get; set; }

        public int? Numero { get; set; }

        public string? Error { get; set; }
    }

    private sealed class RespuestaConsulta
    {
        public bool? Success { get; set; }

        public bool? Existe { get; set; }

        public ComprobanteConsultado? Comprobante { get; set; }

        public string? Error { get; set; }
    }

    private sealed class RespuestaPadron
    {
        public bool? Success { get; set; }

        public bool? Encontrado { get; set; }

        public TraductorPadronArca.ContribuyenteArca? Contribuyente { get; set; }

        public string? Motivo { get; set; }

        public string? Error { get; set; }
    }

    private sealed class ComprobanteConsultado
    {
        public JsonElement? Cae { get; set; }

        public JsonElement? CaeVencimiento { get; set; }

        public JsonElement? ImpTotal { get; set; }

        public JsonElement? DocTipo { get; set; }

        public JsonElement? DocNro { get; set; }

        public JsonElement? CbteFch { get; set; }
    }
}
