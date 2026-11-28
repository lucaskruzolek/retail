using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Domain.Enums;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Emulador de ARCA para desarrollo y pruebas (FE-26, Ley 6): mantiene talonarios en memoria por (CUIT, punto de venta,
/// tipo) y respeta la regla central de ARCA, que solo autoriza el <b>próximo</b> número. Puede simular las fallas que
/// importan al módulo (caída del servicio, rechazo y, sobre todo, una autorización cuya respuesta se pierde) para
/// ejercitar la conciliación sin certificados. Su estado es el "ARCA" de la sesión: se registra como Singleton y es
/// seguro entre hilos.
/// </summary>
public partial class MockArcaClient : IArcaClient
{
    private const string CodigoNumeroOcupado = "10016";
    private const int DiasVigenciaCae = 10;

    private readonly object _candado = new();
    private readonly Dictionary<(string Cuit, int PuntoVenta, TipoComprobanteFiscalEnum Tipo), Talonario> _talonarios = [];
    private readonly ILogger<MockArcaClient> _logger;

    private volatile bool _simularCaidaServicio;
    private bool _rechazarProximaSolicitud;
    private bool _autorizarSinResponder;

    public MockArcaClient(ILogger<MockArcaClient> logger)
    {
        _logger = logger;
    }

    /// <summary>Todas las operaciones fallan como si el sidecar no estuviera: solicitud no enviada, consultas fallidas.</summary>
    public bool SimularCaidaServicio
    {
        get => _simularCaidaServicio;
        set => _simularCaidaServicio = value;
    }

    /// <summary>Retardo artificial de cada operación, para sentir la espera del mostrador. Los tests lo ponen en 0.</summary>
    public int LatenciaSimuladaMs { get; set; } = 20;

    /// <summary>La próxima solicitud de CAE se rechaza con un motivo simulado, sin autorizar nada.</summary>
    public bool RechazarProximaSolicitud
    {
        get { lock (_candado) { return _rechazarProximaSolicitud; } }
        set { lock (_candado) { _rechazarProximaSolicitud = value; } }
    }

    /// <summary>
    /// La próxima solicitud autoriza el número pero responde <c>Incierto</c>, como si la respuesta se hubiera perdido:
    /// es el escenario que prueba la conciliación (FE-14).
    /// </summary>
    public bool AutorizarSinResponder
    {
        get { lock (_candado) { return _autorizarSinResponder; } }
        set { lock (_candado) { _autorizarSinResponder = value; } }
    }

    public async Task<bool> VerificarSaludAsync(CancellationToken cancellationToken = default)
    {
        await EsperarLatenciaAsync(cancellationToken);
        return !SimularCaidaServicio;
    }

    public async Task<ResultadoUltimoAutorizadoDto> ObtenerUltimoAutorizadoAsync(
        string cuitEmisor,
        int puntoVenta,
        TipoComprobanteFiscalEnum tipo,
        CancellationToken cancellationToken = default)
    {
        await EsperarLatenciaAsync(cancellationToken);

        if (SimularCaidaServicio)
        {
            return new ResultadoUltimoAutorizadoDto { Exitoso = false, Motivo = "Servicio simulado caído." };
        }

        lock (_candado)
        {
            return new ResultadoUltimoAutorizadoDto { Exitoso = true, Numero = TalonarioDe(cuitEmisor, puntoVenta, tipo).Ultimo };
        }
    }

    public async Task<RespuestaCaeDto> SolicitarCaeAsync(SolicitudCaeDto solicitud, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        await EsperarLatenciaAsync(cancellationToken);

        if (SimularCaidaServicio)
        {
            return new RespuestaCaeDto
            {
                Resultado = ResultadoSolicitudFiscalEnum.NoEnviado,
                Motivo = "Servicio simulado caído."
            };
        }

        lock (_candado)
        {
            var talonario = TalonarioDe(solicitud.CuitEmisor, solicitud.PuntoVenta, solicitud.TipoComprobante);

            if (solicitud.Numero != talonario.Ultimo + 1)
            {
                return new RespuestaCaeDto
                {
                    Resultado = ResultadoSolicitudFiscalEnum.NumeroOcupado,
                    Motivo = $"El número {solicitud.Numero} no es el próximo a autorizar (último autorizado: {talonario.Ultimo}).",
                    Codigos = [CodigoNumeroOcupado]
                };
            }

            if (_rechazarProximaSolicitud)
            {
                _rechazarProximaSolicitud = false;
                return new RespuestaCaeDto
                {
                    Resultado = ResultadoSolicitudFiscalEnum.Rechazado,
                    Motivo = "Rechazo simulado de ARCA.",
                    Codigos = ["10000"]
                };
            }

            var cae = GenerarCae(solicitud);
            var vencimiento = solicitud.FechaComprobante.AddDays(DiasVigenciaCae);
            talonario.Autorizar(solicitud.Numero, new ComprobanteEmitido(
                cae,
                vencimiento,
                solicitud.FechaComprobante,
                solicitud.Desglose.ImporteTotal,
                solicitud.Receptor.TipoDocumento,
                solicitud.Receptor.NumeroDocumento));

            LogAutorizado(_logger, solicitud.PuntoVenta, solicitud.Numero);

            if (_autorizarSinResponder)
            {
                _autorizarSinResponder = false;
                return new RespuestaCaeDto
                {
                    Resultado = ResultadoSolicitudFiscalEnum.Incierto,
                    Motivo = "Respuesta perdida simulada: ARCA autorizó el número pero no se recibió la respuesta."
                };
            }

            return new RespuestaCaeDto
            {
                Resultado = ResultadoSolicitudFiscalEnum.Autorizado,
                Cae = cae,
                FechaVtoCae = vencimiento,
                NumeroComprobante = solicitud.Numero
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
        await EsperarLatenciaAsync(cancellationToken);

        if (SimularCaidaServicio)
        {
            return new ResultadoConsultaComprobanteDto
            {
                Resultado = ResultadoConsultaComprobanteEnum.Indeterminado,
                Motivo = "Servicio simulado caído."
            };
        }

        lock (_candado)
        {
            var talonario = TalonarioDe(cuitEmisor, puntoVenta, tipo);

            if (!talonario.Comprobantes.TryGetValue(numero, out var emitido))
            {
                return new ResultadoConsultaComprobanteDto { Resultado = ResultadoConsultaComprobanteEnum.NoExiste };
            }

            return new ResultadoConsultaComprobanteDto
            {
                Resultado = ResultadoConsultaComprobanteEnum.Existe,
                Cae = emitido.Cae,
                FechaVtoCae = emitido.FechaVtoCae,
                FechaComprobante = emitido.FechaComprobante,
                ImporteTotal = emitido.ImporteTotal,
                TipoDocumentoReceptor = emitido.TipoDocumento,
                NumeroDocumentoReceptor = emitido.NumeroDocumento
            };
        }
    }

    /// <summary>Debe llamarse con el candado tomado.</summary>
    private Talonario TalonarioDe(string cuit, int puntoVenta, TipoComprobanteFiscalEnum tipo)
    {
        var clave = (cuit, puntoVenta, tipo);
        if (!_talonarios.TryGetValue(clave, out var talonario))
        {
            talonario = new Talonario();
            _talonarios[clave] = talonario;
        }

        return talonario;
    }

    private async Task EsperarLatenciaAsync(CancellationToken cancellationToken)
    {
        if (LatenciaSimuladaMs > 0)
        {
            await Task.Delay(LatenciaSimuladaMs, cancellationToken);
        }
    }

    /// <summary>CAE de 14 dígitos derivado del talonario y el número: el mismo comprobante siempre recibe el mismo CAE.</summary>
    private static string GenerarCae(SolicitudCaeDto solicitud)
    {
        var semilla = string.Create(
            CultureInfo.InvariantCulture,
            $"{solicitud.CuitEmisor}|{solicitud.PuntoVenta}|{(int)solicitud.TipoComprobante}|{solicitud.Numero}");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(semilla));
        var valor = BitConverter.ToUInt64(hash, 0) % 100_000_000_000_000UL;
        return valor.ToString("D14", CultureInfo.InvariantCulture);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "MockArcaClient: autorizado el número {Numero} del punto de venta {PuntoVenta}")]
    private static partial void LogAutorizado(ILogger logger, int puntoVenta, int numero);

    private sealed record ComprobanteEmitido(
        string Cae,
        DateOnly FechaVtoCae,
        DateOnly FechaComprobante,
        decimal ImporteTotal,
        TipoDocumentoEnum? TipoDocumento,
        string? NumeroDocumento);

    private sealed class Talonario
    {
        public int Ultimo { get; private set; }

        public Dictionary<int, ComprobanteEmitido> Comprobantes { get; } = [];

        public void Autorizar(int numero, ComprobanteEmitido comprobante)
        {
            Comprobantes[numero] = comprobante;
            Ultimo = numero;
        }
    }
}
