using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Entities;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Consulta de gastos: <c>AsNoTracking</c>, filtros, orden y suma resueltos en SQL Server (Ley 8). El filtro global de
/// borrado lógico excluye los gastos anulados.
/// </summary>
public class GastoQueryService : IGastoQueryService
{
    private readonly RetailDbContext _context;

    public GastoQueryService(RetailDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ListadoGastosDto> ListarAsync(
        FiltroGastosDto filtro,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);

        var gastos = GastosDelRango(filtro.Desde, filtro.Hasta);

        if (filtro.Categoria is { } categoria)
        {
            gastos = gastos.Where(g => g.Categoria == categoria);
        }

        if (filtro.TipoComprobante is { } tipo)
        {
            gastos = gastos.Where(g => g.TipoComprobante == tipo);
        }

        if (filtro.IdProveedor is { } idProveedor)
        {
            gastos = gastos.Where(g => g.IdProveedor == idProveedor);
        }

        var total = await gastos.SumAsync(g => (decimal?)g.Monto, cancellationToken) ?? 0m;

        var filas = await gastos
            .OrderByDescending(g => g.FechaEmision)
            .ThenByDescending(g => g.Id)
            .Select(g => new GastoDto
            {
                IdGasto = g.Id,
                FechaEmision = g.FechaEmision,
                Monto = g.Monto,
                Categoria = g.Categoria,
                Descripcion = g.Descripcion,
                TipoComprobante = g.TipoComprobante,
                NumeroComprobante = g.NumeroComprobante,
                IdProveedor = g.IdProveedor,
                ProveedorRazonSocial = g.Proveedor == null ? null : g.Proveedor.RazonSocial
            })
            .ToListAsync(cancellationToken);

        return new ListadoGastosDto { Filas = filas, Total = total };
    }

    public async Task<decimal> ObtenerTotalAsync(
        DateOnly desde,
        DateOnly hasta,
        CancellationToken cancellationToken = default)
    {
        return await GastosDelRango(desde, hasta)
            .SumAsync(g => (decimal?)g.Monto, cancellationToken) ?? 0m;
    }

    /// <summary>
    /// <c>FechaEmision</c> es el día del comprobante: se compara como día, sin zona horaria (igual que las compras).
    /// </summary>
    private IQueryable<Gasto> GastosDelRango(DateOnly desde, DateOnly hasta)
    {
        DateTime inicio = desde.ToDateTime(TimeOnly.MinValue);
        DateTime finExclusivo = hasta.AddDays(1).ToDateTime(TimeOnly.MinValue);

        return _context.Gastos
            .AsNoTracking()
            .Where(g => g.FechaEmision >= inicio && g.FechaEmision < finExclusivo);
    }
}
