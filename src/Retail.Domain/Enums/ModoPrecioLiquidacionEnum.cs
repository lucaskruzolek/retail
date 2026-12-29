namespace Retail.Domain.Enums;

/// <summary>
/// Precios con los que se cobra una liquidación de cuenta corriente (Módulo 5.10, LQ-04). Se elige uno para toda la
/// liquidación, después de comparar los dos totales.
/// </summary>
public enum ModoPrecioLiquidacionEnum
{
    /// <summary>Se mantienen los precios del día de cada venta.</summary>
    Original = 1,

    /// <summary>Se cobran los precios de catálogo del día de la liquidación.</summary>
    Actualizado = 2
}
