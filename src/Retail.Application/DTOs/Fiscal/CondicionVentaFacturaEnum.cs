namespace Retail.Application.DTOs.Fiscal;

/// <summary>Condición de venta que se imprime en la factura.</summary>
public enum CondicionVentaFacturaEnum
{
    /// <summary>La venta se pagó en el acto.</summary>
    Contado = 1,

    /// <summary>La venta tiene un pago a cuenta corriente.</summary>
    CuentaCorriente = 2
}
