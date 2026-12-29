using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>Lecturas de la liquidación de cuenta corriente (RF-39), sin Change Tracker (Ley 8).</summary>
public class LiquidacionQueryService : ILiquidacionQueryService
{
    private readonly RetailDbContext _context;

    public LiquidacionQueryService(RetailDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IReadOnlyList<VentaALiquidar>> ObtenerPendientesAsync(
        int idCliente,
        CancellationToken cancellationToken = default)
    {
        // Dos consultas en lugar de una con los renglones anidados: unir ventas y renglones repetiría los datos de la
        // venta en cada fila.
        var pendientes = _context.Ventas
            .AsNoTracking()
            .Where(v => v.IdCliente == idCliente
                && v.CuentaCorrienteCanceladaEn == null
                && v.Pagos.Any(p => p.MedioPago == MedioPagoEnum.CuentaCorriente));

        var ventas = await pendientes
            .OrderBy(v => v.FechaHora)
            .ThenBy(v => v.Id)
            .Select(v => new
            {
                v.Id,
                v.FechaHora,
                v.Total,
                EnCuenta = v.Pagos.Where(p => p.MedioPago == MedioPagoEnum.CuentaCorriente).Sum(p => p.Monto),
                v.TipoDescuento,
                v.ValorDescuento,
                v.Descuento,
                TieneComprobante = _context.ComprobantesFiscales.Any(c => c.IdVenta == v.Id)
            })
            .ToListAsync(cancellationToken);

        // IgnoreQueryFilters: un artículo dado de baja sigue siendo parte de la venta (LQ-09). La baja lógica de la venta
        // y del renglón se filtra a mano.
        var articulos = await (
            from detalle in _context.DetallesVenta.IgnoreQueryFilters().AsNoTracking()
            join venta in _context.Ventas on detalle.IdVenta equals venta.Id
            join articulo in _context.Articulos on detalle.IdArticulo equals articulo.Id
            where detalle.DeletedAt == null
                && venta.DeletedAt == null
                && venta.IdCliente == idCliente
                && venta.CuentaCorrienteCanceladaEn == null
                && venta.Pagos.Any(p => p.MedioPago == MedioPagoEnum.CuentaCorriente)
            orderby detalle.Id
            select new
            {
                detalle.IdVenta,
                detalle.IdArticulo,
                articulo.Descripcion,
                detalle.Cantidad,
                detalle.PrecioUnitario,
                detalle.TipoDescuento,
                detalle.ValorDescuento,
                detalle.SubtotalItem,
                PrecioDeHoy = articulo.DeletedAt == null ? (decimal?)articulo.PrecioVenta : null,
                detalle.TratamientoIva
            })
            .ToListAsync(cancellationToken);

        var articulosPorVenta = articulos.ToLookup(
            a => a.IdVenta,
            a => new ArticuloALiquidar(
                a.IdArticulo,
                a.Descripcion,
                a.Cantidad,
                a.PrecioUnitario,
                DescuentoComercial.Desde(a.TipoDescuento, a.ValorDescuento),
                a.SubtotalItem,
                a.PrecioDeHoy,
                a.TratamientoIva));

        return ventas
            .Select(v => new VentaALiquidar(
                v.Id,
                v.FechaHora,
                v.Total,
                v.EnCuenta,
                DescuentoComercial.Desde(v.TipoDescuento, v.ValorDescuento),
                v.Descuento,
                v.TieneComprobante,
                articulosPorVenta[v.Id].ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<LiquidacionFilaDto>> ListarAsync(int idCliente, CancellationToken cancellationToken = default)
    {
        var filas = await (
            from liquidacion in _context.LiquidacionesCuentaCorriente.AsNoTracking()
            where liquidacion.IdCliente == idCliente
            join comprobante in _context.ComprobantesFiscales.AsNoTracking()
                on (int?)liquidacion.Id equals comprobante.IdLiquidacion into comprobantes
            from comprobante in comprobantes.DefaultIfEmpty()
            orderby liquidacion.FechaHora descending, liquidacion.Id descending
            select new
            {
                liquidacion.Id,
                liquidacion.FechaHora,
                CantidadVentas = liquidacion.Ventas.Count,
                liquidacion.ModoPrecio,
                liquidacion.Total,
                liquidacion.TotalFacturable,
                Estado = comprobante != null ? (EstadoComprobanteFiscalEnum?)comprobante.Estado : null,
                PuntoVenta = comprobante != null ? (int?)comprobante.PuntoVenta : null,
                Numero = comprobante != null ? comprobante.NumeroComprobante : null
            })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new LiquidacionFilaDto
            {
                IdLiquidacion = f.Id,
                FechaHora = f.FechaHora,
                CantidadVentas = f.CantidadVentas,
                ModoPrecio = f.ModoPrecio,
                Total = f.Total,
                TotalFacturable = f.TotalFacturable,
                EstadoComprobante = f.Estado,
                NumeroComprobante = f.PuntoVenta is int puntoVenta && f.Numero is int numero ? $"{puntoVenta:D5}-{numero:D8}" : null
            })
            .ToList();
    }
}
