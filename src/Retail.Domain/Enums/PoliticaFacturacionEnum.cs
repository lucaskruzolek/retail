namespace Retail.Domain.Enums;

/// <summary>
/// Política del comercio para sugerir, en el cobro, si la venta se factura (Módulo 5.5, VF-02). Es solo una
/// sugerencia: el cajero puede cambiar el check <i>Facturar</i> en cada cobro.
/// </summary>
public enum PoliticaFacturacionEnum
{
    /// <summary>Todas las ventas se sugieren facturadas. Es el valor de fábrica: toda venta debe documentarse.</summary>
    SiempreFacturar = 0,

    /// <summary>
    /// Se sugiere facturar si algún pago no es en efectivo ni por transferencia o QR (tarjetas, cuenta corriente y
    /// pagos mixtos con tarjeta). Es una decisión explícita del Gerente.
    /// </summary>
    SegunMedioDePago = 1
}
