using Retail.Application.DTOs.Fiscal;
using Retail.Domain.Enums;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Puerto hacia el sidecar fiscal (IS-03, FE-01): la capa anticorrupción que habla con ARCA. Ninguna operación lanza
/// por fallas de red o de ARCA: las informa en el resultado, distinguiendo siempre lo cierto de lo incierto (FE-14).
/// Solo propaga <see cref="OperationCanceledException"/> cuando se cancela el <see cref="CancellationToken"/> del
/// llamador. El certificado, la clave y el entorno son configuración de cada equipo (FE-25) y no forman parte del
/// contrato; el CUIT del comercio sí, porque vive en la base (FE-03).
/// </summary>
public interface IArcaClient
{
    Task<bool> VerificarSaludAsync(CancellationToken cancellationToken = default);

    Task<ResultadoUltimoAutorizadoDto> ObtenerUltimoAutorizadoAsync(
        string cuitEmisor,
        int puntoVenta,
        TipoComprobanteFiscalEnum tipo,
        CancellationToken cancellationToken = default);

    Task<RespuestaCaeDto> SolicitarCaeAsync(SolicitudCaeDto solicitud, CancellationToken cancellationToken = default);

    Task<ResultadoConsultaComprobanteDto> ConsultarComprobanteAsync(
        string cuitEmisor,
        int puntoVenta,
        TipoComprobanteFiscalEnum tipo,
        int numero,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Consulta un CUIT en el padrón de ARCA (constancia de inscripción, Módulo 5.6, PA-08) en nombre del CUIT del
    /// comercio. Nunca lanza por fallas de red o de ARCA: las informa como
    /// <see cref="EstadoConsultaPadronEnum.NoDisponible"/>. Solo propaga <see cref="OperationCanceledException"/>
    /// cuando se cancela el token del llamador.
    /// </summary>
    Task<ResultadoConsultaPadronDto> ConsultarPadronAsync(
        string cuitEmisor,
        string cuitConsultado,
        CancellationToken cancellationToken = default);
}
