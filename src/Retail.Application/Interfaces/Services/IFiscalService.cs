using Retail.Application.DTOs.Fiscal;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Orquestación de la facturación electrónica (RF-16 a RF-18): reserva de número, solicitud de CAE, conciliación de
/// resultados inciertos y reintento en lote. Ninguna operación lanza por fallas de ARCA (RF-17): las refleja en el
/// estado del comprobante.
/// </summary>
public interface IFiscalService
{
    /// <summary>
    /// Emite, o concilia si estaba incierto, el comprobante de una venta ya confirmada. Devuelve <c>null</c> si la venta
    /// no tiene comprobante (facturación inactiva al cobrar, FE-31, o total cero, FE-30).
    /// </summary>
    Task<ComprobanteFiscalDto?> EmitirAsync(int idVenta, CancellationToken cancellationToken = default);

    /// <summary>
    /// Estado actual del comprobante de una venta, o <c>null</c> si no tiene. Lo usa el cobro para releer lo que dejó
    /// una emisión interrumpida por el presupuesto de tiempo (FE-11).
    /// </summary>
    Task<ComprobanteFiscalDto?> ObtenerPorVentaAsync(int idVenta, CancellationToken cancellationToken = default);

    Task<ComprobantesFiscalesPaginadosDto> ListarNoAutorizadosAsync(
        ConsultaComprobantesFiscalesDto consulta,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reintento en lote, solo para el Gerente: secuencial por talonario y número, con progreso (cantidad procesada) y
    /// cancelable entre comprobantes (FE-23).
    /// </summary>
    Task<ReintentoLoteResultadoDto> ReintentarLoteAsync(
        int idActor,
        IReadOnlyList<int> idsComprobantes,
        IProgress<int>? progreso = null,
        CancellationToken cancellationToken = default);

    Task<bool> VerificarServicioAsync(CancellationToken cancellationToken = default);
}
