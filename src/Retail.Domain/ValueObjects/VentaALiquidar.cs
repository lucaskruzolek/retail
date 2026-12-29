namespace Retail.Domain.ValueObjects;

/// <summary>Venta de cuenta corriente pendiente de cancelar: la entrada del cálculo de una liquidación.</summary>
/// <param name="IdVenta">Venta pendiente.</param>
/// <param name="FechaHora">Instante UTC de la venta.</param>
/// <param name="Total">Total de la venta.</param>
/// <param name="ImporteCuentaCorriente">Parte del total que se cargó en la cuenta corriente.</param>
/// <param name="DescuentoGeneral">Descuento de la compra entera, o <c>null</c>.</param>
/// <param name="ImporteDescuentoGeneral">Importe que ese descuento restó en la venta.</param>
/// <param name="TieneComprobante">Si la venta ya tiene un comprobante fiscal propio, en cualquier estado.</param>
/// <param name="Articulos">Renglones de la venta.</param>
public sealed record VentaALiquidar(
    int IdVenta,
    DateTime FechaHora,
    decimal Total,
    decimal ImporteCuentaCorriente,
    DescuentoComercial? DescuentoGeneral,
    decimal ImporteDescuentoGeneral,
    bool TieneComprobante,
    IReadOnlyList<ArticuloALiquidar> Articulos)
{
    /// <summary>
    /// La venta se cobra a su importe original y queda fuera de la factura única (LQ-18): ya tiene su comprobante, o una
    /// parte se pagó con otro medio.
    /// </summary>
    public bool SoloCobro => TieneComprobante || ImporteCuentaCorriente != Total;
}
