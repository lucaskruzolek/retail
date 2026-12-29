using Retail.Application.DTOs.Liquidaciones;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Lo que se factura, venga de una venta o de una liquidación de cuenta corriente (LQ-17). Con esta forma común hay un
/// solo camino de emisión, de PDF y de ticket.
/// </summary>
internal sealed record DocumentoFacturable(
    int? IdCliente,
    bool EsCuentaCorriente,
    IReadOnlyList<DocumentoFacturable.Renglon> Renglones,
    decimal Subtotal,
    decimal Descuento,
    decimal Total)
{
    /// <summary>Un renglón a facturar, con IVA incluido. Sin descripción propia, se usa la del catálogo.</summary>
    internal sealed record Renglon(
        int IdArticulo,
        string? Descripcion,
        int Cantidad,
        decimal PrecioUnitario,
        decimal Bonificacion,
        decimal Importe,
        TratamientoIvaEnum TratamientoIva);

    public static DocumentoFacturable Desde(Venta venta)
    {
        return new DocumentoFacturable(
            venta.IdCliente,
            venta.TotalCuentaCorriente > 0m,
            venta.Detalles
                .Select(d => new Renglon(
                    d.IdArticulo, null, d.Cantidad, d.PrecioUnitario, d.MontoDescuento, d.SubtotalItem, d.TratamientoIva))
                .ToList(),
            venta.Subtotal,
            venta.Descuento,
            venta.Total);
    }

    /// <summary>
    /// El descuento general de cada venta ya está dentro de sus renglones (LQ-11), así que la factura no lleva descuento
    /// aparte.
    /// </summary>
    public static DocumentoFacturable Desde(LiquidacionCuentaCorriente liquidacion)
    {
        return new DocumentoFacturable(
            liquidacion.IdCliente,
            true,
            Agrupar(liquidacion.Renglones),
            liquidacion.TotalFacturable,
            0m,
            liquidacion.TotalFacturable);
    }

    public DesgloseIva CalcularDesglose(TipoComprobanteFiscalEnum tipo)
    {
        return DesgloseIva.Calcular(
            Renglones.Select(r => new RenglonGravable(r.TratamientoIva, r.Importe)).ToList(),
            Descuento,
            tipo);
    }

    public IReadOnlyList<RenglonLiquidacionDto> MapearRenglones()
    {
        return Renglones
            .Select(r => new RenglonLiquidacionDto
            {
                Descripcion = r.Descripcion ?? string.Empty,
                Cantidad = r.Cantidad,
                Precio = r.PrecioUnitario,
                Bonificacion = r.Bonificacion,
                Importe = r.Importe,
                TratamientoIva = r.TratamientoIva
            })
            .ToList();
    }

    /// <summary>
    /// Junta las entregas del mismo artículo con igual precio e IVA. Las bonificadas quedan sueltas: su importe no es
    /// cantidad por precio.
    /// </summary>
    private static List<Renglon> Agrupar(IEnumerable<RenglonLiquidacion> renglones)
    {
        return renglones
            .GroupBy(r => (r.IdArticulo, r.PrecioAplicado, r.TratamientoIva, Suelto: r.Bonificacion > 0m ? (r.IdVenta, r.IdArticulo) : (0, 0)))
            .Select(g => new Renglon(
                g.Key.IdArticulo,
                g.First().Descripcion,
                g.Sum(r => r.Cantidad),
                g.Key.PrecioAplicado,
                g.Sum(r => r.Bonificacion),
                g.Sum(r => r.Importe),
                g.Key.TratamientoIva))
            .ToList();
    }
}
