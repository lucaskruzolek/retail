using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Common;

/// <summary>
/// Cálculo de una liquidación de cuenta corriente (Módulo 5.10). Es la única regla: la usan la comparación que ve el
/// operador y la confirmación, así que ambos totales coinciden siempre.
/// </summary>
public static class ReglasLiquidacion
{
    /// <summary>Importe de un renglón ya liquidado.</summary>
    /// <param name="Articulo">Renglón de origen.</param>
    /// <param name="PrecioAplicado">Precio unitario que se cobra.</param>
    /// <param name="Bonificacion">Descuento de la línea más su parte del descuento general.</param>
    /// <param name="Importe">Importe final: cantidad por precio menos la bonificación.</param>
    public sealed record RenglonCalculado(ArticuloALiquidar Articulo, decimal PrecioAplicado, decimal Bonificacion, decimal Importe);

    /// <summary>
    /// Calcula los renglones facturables de una venta con los precios del modo elegido. Los descuentos se conservan
    /// (LQ-10) y el general se reparte entre los renglones de su propia venta (LQ-11). Una venta de solo cobro no tiene
    /// renglones facturables.
    /// </summary>
    public static IReadOnlyList<RenglonCalculado> CalcularRenglones(VentaALiquidar venta, ModoPrecioLiquidacionEnum modo)
    {
        ArgumentNullException.ThrowIfNull(venta);
        ExigirModo(modo);

        if (venta.SoloCobro)
        {
            return [];
        }

        bool actualiza = modo == ModoPrecioLiquidacionEnum.Actualizado;
        var lineas = venta.Articulos.Select(a => CalcularLinea(a, actualiza)).ToList();
        decimal subtotal = lineas.Sum(l => l.Neto);
        decimal descuentoGeneral = actualiza
            ? venta.DescuentoGeneral?.CalcularSobre(subtotal) ?? 0m
            : venta.ImporteDescuentoGeneral;
        var partes = Prorratear(descuentoGeneral, lineas.Select(l => l.Neto).ToList());

        return lineas
            .Select((l, i) =>
            {
                decimal importe = l.Neto - partes[i];
                return new RenglonCalculado(l.Articulo, l.Precio, l.Articulo.Cantidad * l.Precio - importe, importe);
            })
            .ToList();
    }

    /// <summary>
    /// Importe con el que se cancela la venta en el modo elegido. Una venta de solo cobro mantiene siempre lo que se
    /// cargó en la cuenta (LQ-18).
    /// </summary>
    public static decimal CalcularImporte(VentaALiquidar venta, ModoPrecioLiquidacionEnum modo)
    {
        ArgumentNullException.ThrowIfNull(venta);

        return venta.SoloCobro ? venta.ImporteCuentaCorriente : CalcularRenglones(venta, modo).Sum(r => r.Importe);
    }

    /// <summary>
    /// Dinero ya cobrado que no se aplicó a ninguna venta (LQ-15). Se deduce y no se guarda: es la suma de lo pendiente
    /// menos el saldo.
    /// </summary>
    public static decimal CalcularACuenta(decimal totalPendiente, decimal saldo)
    {
        return Math.Max(0m, totalPendiente - saldo);
    }

    /// <summary>Parte de lo pagado a cuenta que se usa en una liquidación: todo lo disponible, hasta cubrir el total.</summary>
    public static decimal AplicarACuenta(decimal aCuentaDisponible, decimal total)
    {
        return Math.Min(aCuentaDisponible, total);
    }

    internal static void ExigirModo(ModoPrecioLiquidacionEnum modo)
    {
        if (!Enum.IsDefined(modo))
        {
            throw new DomainException("Elija si se mantienen los precios originales o se actualizan a los de hoy.");
        }
    }

    private static (ArticuloALiquidar Articulo, decimal Precio, decimal Neto) CalcularLinea(ArticuloALiquidar articulo, bool actualiza)
    {
        // Sin cambio de precio se conserva el importe guardado en la venta, sin volver a calcular nada.
        if (!actualiza || articulo.PrecioDeHoy is not decimal precioDeHoy || precioDeHoy == articulo.PrecioOriginal)
        {
            return (articulo, articulo.PrecioOriginal, articulo.ImporteOriginal);
        }

        decimal bruto = articulo.Cantidad * precioDeHoy;
        return (articulo, precioDeHoy, bruto - (articulo.Descuento?.CalcularSobre(bruto) ?? 0m));
    }

    /// <summary>
    /// Reparte el descuento en proporción a cada importe. El residuo del redondeo va al de mayor importe, para que la suma
    /// de las partes sea exactamente el descuento.
    /// </summary>
    private static decimal[] Prorratear(decimal descuento, List<decimal> importes)
    {
        var partes = new decimal[importes.Count];
        decimal total = importes.Sum();
        if (descuento <= 0m || total <= 0m)
        {
            return partes;
        }

        int mayor = 0;
        for (int i = 0; i < partes.Length; i++)
        {
            partes[i] = ReglasMonetarias.Redondear(descuento * importes[i] / total);
            if (importes[i] > importes[mayor])
            {
                mayor = i;
            }
        }

        partes[mayor] += descuento - partes.Sum();
        return partes;
    }
}
