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

    /// <summary>
    /// Factura una venta que quedó sin comprobante (Módulo 5.5, VF-07). Crea el comprobante <c>PendienteDeEmision</c> con
    /// el punto de venta de la terminal de esta PC y lo emite con el mismo presupuesto de tiempo que el cobro. Si ARCA
    /// falla no lanza: devuelve el comprobante en su estado actual, que pasa a la Consola Fiscal. El Gerente factura
    /// cualquier venta; los demás roles, solo las del turno abierto de esta terminal (VF-13).
    /// </summary>
    /// <param name="idActor">Usuario que factura.</param>
    /// <param name="idVenta">Venta a facturar.</param>
    /// <param name="idClienteReceptor">
    /// Cliente al que se emite la factura (VF-08), o <c>null</c> para el cliente de la venta (consumidor final si no
    /// tiene). Con un pago en cuenta corriente solo puede ser el cliente de la venta (VF-10). La venta no cambia de
    /// cliente (VF-09).
    /// </param>
    /// <param name="cancellationToken">Cancela la creación del comprobante y la espera de la emisión.</param>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o la venta está fuera de su alcance.</exception>
    /// <exception cref="Domain.Exceptions.DomainException">
    /// La facturación no está activa, la venta no tiene importe, ya tiene comprobante (también si otra terminal ganó la
    /// carrera), el receptor no es válido o esta PC no es una terminal con punto de venta.
    /// </exception>
    Task<ComprobanteFiscalDto?> FacturarVentaAsync(
        int idActor,
        int idVenta,
        int? idClienteReceptor,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Datos de la factura en PDF de una venta (VF-16, RF-33). Exige un comprobante <c>Autorizado</c> y los datos del
    /// emisor completos (VF-15). Mismo alcance por rol que <see cref="FacturarVentaAsync"/>.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o la venta está fuera de su alcance.</exception>
    /// <exception cref="Domain.Exceptions.DomainException">La venta no tiene una factura autorizada o faltan los datos del emisor.</exception>
    Task<FacturaPdfDto> ObtenerFacturaPdfAsync(int idActor, int idVenta, CancellationToken cancellationToken = default);

    /// <summary>Igual que <see cref="EmitirAsync"/>, para la factura única de una liquidación (RF-39).</summary>
    Task<ComprobanteFiscalDto?> EmitirPorLiquidacionAsync(int idLiquidacion, CancellationToken cancellationToken = default);

    /// <summary>Igual que <see cref="ObtenerPorVentaAsync"/>, para una liquidación.</summary>
    Task<ComprobanteFiscalDto?> ObtenerPorLiquidacionAsync(int idLiquidacion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Factura una liquidación que se cobró sin comprobante. El receptor es siempre el cliente de la cuenta (LQ-19). Si ARCA
    /// falla no lanza: el comprobante pasa a la Consola Fiscal. Puede hacerlo cualquier usuario activo.
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">
    /// La facturación no está activa, la liquidación no tiene ventas para facturar o ya tiene comprobante.
    /// </exception>
    Task<ComprobanteFiscalDto> FacturarLiquidacionAsync(int idActor, int idLiquidacion, CancellationToken cancellationToken = default);

    /// <summary>Igual que <see cref="ObtenerFacturaPdfAsync"/>, para la factura única de una liquidación.</summary>
    Task<FacturaPdfDto> ObtenerFacturaPdfDeLiquidacionAsync(int idActor, int idLiquidacion, CancellationToken cancellationToken = default);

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
