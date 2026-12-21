using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.DTOs.Reportes;
using Retail.Domain.Entities;

namespace Retail.Application.Interfaces.Persistence;

/// <summary>
/// Puerto de lectura del monitor del monotributo (Módulo 5.7, MM-16). La implementación agrega en SQL Server
/// (<c>GROUP BY</c>, <c>SUM</c>, <c>TOP</c>) con <c>AsNoTracking</c> (Ley 8) y devuelve importes sin redondear: eso lo
/// hace el servicio. Los registros con borrado lógico nunca se cuentan.
/// </summary>
/// <remarks>
/// Dos tipos de fecha: <c>FechaComprobante</c> y <c>Compra.FechaEmision</c> son días del comercio (se comparan como
/// fechas locales), mientras que las ventas y las cobranzas guardan un instante UTC y viajan en un
/// <see cref="RangoUtcDto"/>.
/// </remarks>
public interface IMonotributoQueryService
{
    /// <summary>
    /// Lo facturado por mes (MM-09): suma de <c>ImporteTotal</c> de los comprobantes <c>Autorizado</c> agrupados por año y
    /// mes de su <c>FechaComprobante</c>, con <c>desde</c> y <c>hasta</c> inclusive. Solo devuelve los meses con datos.
    /// </summary>
    /// <remarks>
    /// Punto de extensión de MM-21: hoy todo comprobante autorizado es una factura y suma. Cuando existan las notas de
    /// crédito, esta consulta debe agrupar también por clase de comprobante y restar las de crédito.
    /// </remarks>
    Task<IReadOnlyList<IngresoMensualFila>> IngresosFacturadosPorMesAsync(
        DateOnly desde,
        DateOnly hasta,
        CancellationToken cancellationToken = default);

    /// <summary>Fecha del comprobante autorizado más antiguo, o <c>null</c> si todavía no hay ninguno.</summary>
    Task<DateOnly?> PrimeraFechaComprobanteAutorizadoAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Cobros por medios electrónicos del rango (MM-12): pagos de ventas y cobranzas de cuenta corriente con medio
    /// <c>TarjetaDebito</c>, <c>TarjetaCredito</c> o <c>TransferenciaQr</c>. El efectivo y la cuenta corriente no cuentan.
    /// </summary>
    Task<decimal> CobrosElectronicosAsync(RangoUtcDto rango, CancellationToken cancellationToken = default);

    /// <summary>
    /// Total de las ventas del rango que no tienen un comprobante autorizado (MM-22). Como en el listado de Ventas
    /// (VF-19), la ausencia de comprobante es «No facturada»; además cuentan acá las que tienen un comprobante pendiente,
    /// incierto o rechazado, porque ARCA todavía no las ve y no suman en <see cref="IngresosFacturadosPorMesAsync"/>.
    /// </summary>
    Task<decimal> VendidoSinFacturarAsync(RangoUtcDto rango, CancellationToken cancellationToken = default);

    /// <summary>
    /// Suma de <c>Compra.Total</c> de las compras con FACTURA y de <c>Gasto.Monto</c> de los gastos con FACTURA, con
    /// <c>FechaEmision</c> entre <paramref name="desde"/> y <paramref name="hasta"/> inclusive (MM-14, MM-29: la causal
    /// es «compras más gastos»). Los remitos no cuentan: ARCA solo ve las facturas emitidas al CUIT del comercio
    /// (MM-28). Las compras y los gastos no tienen estado de anulación: los dados de baja lógica no cuentan.
    /// </summary>
    Task<decimal> ComprasAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lo facturado por día (MM-27): suma de <c>ImporteTotal</c> de los comprobantes <c>Autorizado</c> agrupados por su
    /// <c>FechaComprobante</c>, con <c>desde</c> y <c>hasta</c> inclusive. Solo devuelve los días con datos. Mismo
    /// criterio y mismo punto de extensión de MM-21 que <see cref="IngresosFacturadosPorMesAsync"/>.
    /// </summary>
    Task<IReadOnlyList<ImporteDiarioFila>> FacturadoPorDiaAsync(
        DateOnly desde,
        DateOnly hasta,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Compras y gastos por día (MM-27, MM-29): suma de <c>Compra.Total</c> y de <c>Gasto.Monto</c> agrupada por el día de
    /// <c>FechaEmision</c>, con <c>desde</c> y <c>hasta</c> inclusive y solo del tipo de comprobante pedido (<c>Compra.TipoFactura</c> o
    /// <c>Compra.TipoRemito</c>). Solo devuelve los días con datos.
    /// </summary>
    Task<IReadOnlyList<ImporteDiarioFila>> ComprasPorDiaAsync(
        DateOnly desde,
        DateOnly hasta,
        string tipoComprobante,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Artículos activos con precio de venta mayor a <paramref name="precioMaximo"/> (MM-13): la cantidad total y los
    /// <paramref name="tope"/> más caros, de mayor a menor precio.
    /// </summary>
    Task<(int Cantidad, IReadOnlyList<ArticuloSobrePrecioMaximoDto> Primeros)> ArticulosSobrePrecioMaximoAsync(
        decimal precioMaximo,
        int tope,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Escala vigente a <paramref name="fecha"/>: la activa con la mayor <c>VigenteDesde</c> que no sea posterior, con sus
    /// categorías; <c>null</c> si no hay ninguna. Devuelve la raíz sin seguimiento de cambios, solo para evaluar las
    /// reglas del dominio: para modificarla se la carga por <c>IRepository&lt;EscalaMonotributo&gt;</c>.
    /// </summary>
    Task<EscalaMonotributo?> ObtenerEscalaVigenteAsync(DateOnly fecha, CancellationToken cancellationToken = default);

    /// <summary>Todas las escalas activas con sus categorías, de la más reciente a la más antigua. Sin seguimiento.</summary>
    Task<IReadOnlyList<EscalaMonotributo>> ListarEscalasAsync(CancellationToken cancellationToken = default);
}
