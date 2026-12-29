using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Monotributo.Consultas;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Consultas de lectura del monitor del monotributo (Módulo 5.7, MM-16). Todas componen <c>IQueryable</c> con
/// <c>AsNoTracking</c> y se resuelven completas en SQL Server (Ley 8): <c>GROUP BY</c>, <c>SUM</c>, <c>COUNT</c> y
/// <c>TOP</c>. El filtro global de borrado lógico de cada tabla excluye sus registros dados de baja.
/// </summary>
public class MonotributoQueryService : IMonotributoQueryService
{
    /// <summary>Medios de pago que dejan rastro bancario y que ARCA puede ver (MM-12).</summary>
    private static readonly MedioPagoEnum[] MediosElectronicos =
    [
        MedioPagoEnum.TarjetaDebito,
        MedioPagoEnum.TarjetaCredito,
        MedioPagoEnum.TransferenciaQr
    ];

    private readonly RetailDbContext _context;

    public MonotributoQueryService(RetailDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IReadOnlyList<IngresoMensualFila>> IngresosFacturadosPorMesAsync(
        DateOnly desde,
        DateOnly hasta,
        CancellationToken cancellationToken = default)
    {
        // Punto de extensión de MM-21: hoy solo hay facturas y todas suman. Con notas de crédito, agrupar también por
        // clase de comprobante y restar las de crédito acá, en SQL.
        return await _context.ComprobantesFiscales
            .AsNoTracking()
            .Where(c => c.Estado == EstadoComprobanteFiscalEnum.Autorizado
                && c.FechaComprobante != null
                && c.FechaComprobante >= desde
                && c.FechaComprobante <= hasta)
            .GroupBy(c => new { c.FechaComprobante!.Value.Year, c.FechaComprobante!.Value.Month })
            .OrderBy(g => g.Key.Year)
            .ThenBy(g => g.Key.Month)
            .Select(g => new IngresoMensualFila(g.Key.Year, g.Key.Month, g.Sum(c => c.ImporteTotal)))
            .ToListAsync(cancellationToken);
    }

    public async Task<DateOnly?> PrimeraFechaComprobanteAutorizadoAsync(CancellationToken cancellationToken = default)
    {
        return await _context.ComprobantesFiscales
            .AsNoTracking()
            .Where(c => c.Estado == EstadoComprobanteFiscalEnum.Autorizado)
            .MinAsync(c => c.FechaComprobante, cancellationToken);
    }

    public async Task<decimal> CobrosElectronicosAsync(RangoUtcDto rango, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rango);

        DateTime desde = rango.DesdeUtc;
        DateTime hasta = rango.HastaExclusivoUtc;

        // La fecha de un pago es la de su venta: el pago no guarda la suya.
        var pagos = await (
            from p in _context.PagosVenta.AsNoTracking()
            join v in _context.Ventas.AsNoTracking() on p.IdVenta equals v.Id
            where v.FechaHora >= desde && v.FechaHora < hasta && MediosElectronicos.Contains(p.MedioPago)
            select (decimal?)p.Monto)
            .SumAsync(cancellationToken) ?? 0m;

        var cobranzas = await _context.CobranzasClientes
            .AsNoTracking()
            .Where(c => c.FechaHora >= desde && c.FechaHora < hasta && MediosElectronicos.Contains(c.MedioPago))
            .SumAsync(c => (decimal?)c.Monto, cancellationToken) ?? 0m;

        return pagos + cobranzas;
    }

    public async Task<decimal> VendidoSinFacturarAsync(RangoUtcDto rango, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rango);

        DateTime desde = rango.DesdeUtc;
        DateTime hasta = rango.HastaExclusivoUtc;

        // Anti-semi-join (NOT EXISTS): la venta cuenta mientras no tenga un comprobante autorizado, propio o de la
        // liquidación que la incluye (RF-39).
        return await _context.Ventas
            .AsNoTracking()
            .Where(v => v.FechaHora >= desde && v.FechaHora < hasta
                && !_context.ComprobantesFiscales.Any(c => c.IdVenta == v.Id && c.Estado == EstadoComprobanteFiscalEnum.Autorizado)
                && !_context.VentasLiquidadas.Any(l => l.IdVenta == v.Id && !l.SoloCobro
                    && _context.ComprobantesFiscales.Any(c =>
                        c.IdLiquidacion == l.IdLiquidacion && c.Estado == EstadoComprobanteFiscalEnum.Autorizado)))
            .SumAsync(v => (decimal?)v.Total, cancellationToken) ?? 0m;
    }

    public async Task<decimal> ComprasAsync(DateOnly desde, DateOnly hasta, CancellationToken cancellationToken = default)
    {
        // MM-28: solo las facturas, que son lo que ARCA ve. Los remitos no cuentan para la causal. MM-29: la causal es
        // «compras más gastos», así que los gastos con factura suman junto a las compras.
        var compras = await ComprasDelRango(desde, hasta, Compra.TipoFactura)
            .SumAsync(c => (decimal?)c.Total, cancellationToken) ?? 0m;
        var gastos = await GastosDelRango(desde, hasta, Compra.TipoFactura)
            .SumAsync(g => (decimal?)g.Monto, cancellationToken) ?? 0m;

        return compras + gastos;
    }

    public async Task<IReadOnlyList<ImporteDiarioFila>> FacturadoPorDiaAsync(
        DateOnly desde,
        DateOnly hasta,
        CancellationToken cancellationToken = default)
    {
        // Mismo filtro que IngresosFacturadosPorMesAsync (y el mismo punto de extensión de MM-21), agrupado por día.
        return await _context.ComprobantesFiscales
            .AsNoTracking()
            .Where(c => c.Estado == EstadoComprobanteFiscalEnum.Autorizado
                && c.FechaComprobante != null
                && c.FechaComprobante >= desde
                && c.FechaComprobante <= hasta)
            .GroupBy(c => c.FechaComprobante!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new ImporteDiarioFila(g.Key, g.Sum(c => c.ImporteTotal)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ImporteDiarioFila>> ComprasPorDiaAsync(
        DateOnly desde,
        DateOnly hasta,
        string tipoComprobante,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tipoComprobante);

        // GROUP BY CONVERT(date, fecha_emision) en SQL; el DateTime del día se pasa a DateOnly recién en memoria, sobre
        // las filas ya agregadas (a lo sumo una por día).
        var filas = await ComprasDelRango(desde, hasta, tipoComprobante)
            .GroupBy(c => c.FechaEmision.Date)
            .OrderBy(g => g.Key)
            .Select(g => new { Dia = g.Key, Importe = g.Sum(c => c.Total) })
            .ToListAsync(cancellationToken);

        // MM-29: los gastos del mismo tipo de comprobante suman al día de su emisión. Ambas consultas ya vienen agregadas
        // por día en SQL (a lo sumo una fila por día cada una); acá solo se juntan.
        var filasGastos = await GastosDelRango(desde, hasta, tipoComprobante)
            .GroupBy(g => g.FechaEmision.Date)
            .Select(g => new { Dia = g.Key, Importe = g.Sum(x => x.Monto) })
            .ToListAsync(cancellationToken);

        return filas.Concat(filasGastos)
            .GroupBy(f => f.Dia)
            .OrderBy(g => g.Key)
            .Select(g => new ImporteDiarioFila(DateOnly.FromDateTime(g.Key), g.Sum(f => f.Importe)))
            .ToList();
    }

    /// <summary>
    /// Compras de un tipo de comprobante con <c>FechaEmision</c> entre dos días inclusive. <c>FechaEmision</c> es el día
    /// que figura en el comprobante del proveedor: se compara como día, sin zona horaria.
    /// </summary>
    private IQueryable<Compra> ComprasDelRango(DateOnly desde, DateOnly hasta, string tipoComprobante)
    {
        DateTime inicio = desde.ToDateTime(TimeOnly.MinValue);
        DateTime finExclusivo = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return _context.Compras
            .AsNoTracking()
            .Where(c => c.TipoComprobante == tipoComprobante && c.FechaEmision >= inicio && c.FechaEmision < finExclusivo);
    }

    /// <summary>
    /// Gastos de un tipo de comprobante con <c>FechaEmision</c> entre dos días inclusive (mismo criterio de día que las
    /// compras, MM-29).
    /// </summary>
    private IQueryable<Gasto> GastosDelRango(DateOnly desde, DateOnly hasta, string tipoComprobante)
    {
        DateTime inicio = desde.ToDateTime(TimeOnly.MinValue);
        DateTime finExclusivo = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return _context.Gastos
            .AsNoTracking()
            .Where(g => g.TipoComprobante == tipoComprobante && g.FechaEmision >= inicio && g.FechaEmision < finExclusivo);
    }

    public async Task<(int Cantidad, IReadOnlyList<ArticuloSobrePrecioMaximoDto> Primeros)> ArticulosSobrePrecioMaximoAsync(
        decimal precioMaximo,
        int tope,
        CancellationToken cancellationToken = default)
    {
        var sobrePrecio = _context.Articulos
            .AsNoTracking()
            .Where(a => a.PrecioVenta > precioMaximo);

        var cantidad = await sobrePrecio.CountAsync(cancellationToken);

        var primeros = await sobrePrecio
            .OrderByDescending(a => a.PrecioVenta)
            .ThenBy(a => a.Id)
            .Take(tope)
            .Select(a => new ArticuloSobrePrecioMaximoDto(a.Id, a.CodigoBarras, a.Descripcion, a.PrecioVenta))
            .ToListAsync(cancellationToken);

        return (cantidad, primeros);
    }

    public async Task<EscalaMonotributo?> ObtenerEscalaVigenteAsync(DateOnly fecha, CancellationToken cancellationToken = default)
    {
        return await _context.EscalasMonotributo
            .AsNoTracking()
            .Include(e => e.Categorias)
            .Where(e => e.VigenteDesde <= fecha)
            .OrderByDescending(e => e.VigenteDesde)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EscalaMonotributo>> ListarEscalasAsync(CancellationToken cancellationToken = default)
    {
        return await _context.EscalasMonotributo
            .AsNoTracking()
            .Include(e => e.Categorias)
            .OrderByDescending(e => e.VigenteDesde)
            .ToListAsync(cancellationToken);
    }
}
