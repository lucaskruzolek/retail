using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Consulta de la Consola Fiscal (IU-07, RF-18): comprobantes no autorizados con la fecha del cobro y el nombre del
/// cliente. El comprobante referencia a su venta o a su liquidación solo por identidad (FE-16, LQ-17), así que el vínculo
/// se resuelve con un <c>LEFT JOIN</c> a cada una. Filtro, orden y paginado se evalúan en SQL Server y se proyectan a DTO sin Change Tracker
/// (Ley 8).
/// </summary>
public class ComprobanteFiscalQueryService : IComprobanteFiscalQueryService
{
    private const string ConsumidorFinal = "Consumidor Final";

    private readonly RetailDbContext _context;

    public ComprobanteFiscalQueryService(RetailDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ComprobantesFiscalesPaginadosDto> ListarNoAutorizadosAsync(
        ConsultaComprobantesFiscalesDto consulta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        // Sin estados pedidos, la consola lista todo lo que todavía no está autorizado.
        var estados = consulta.Estados.Count > 0
            ? consulta.Estados.ToList()
            : Enum.GetValues<EstadoComprobanteFiscalEnum>()
                .Where(e => e != EstadoComprobanteFiscalEnum.Autorizado)
                .ToList();

        var query =
            from comprobante in _context.ComprobantesFiscales.AsNoTracking()
            where estados.Contains(comprobante.Estado)
            join venta in _context.Ventas.AsNoTracking() on comprobante.IdVenta equals (int?)venta.Id into ventas
            from venta in ventas.DefaultIfEmpty()
            join liquidacion in _context.LiquidacionesCuentaCorriente.AsNoTracking()
                on comprobante.IdLiquidacion equals (int?)liquidacion.Id into liquidaciones
            from liquidacion in liquidaciones.DefaultIfEmpty()
            where venta != null || liquidacion != null
            join cliente in _context.Clientes.AsNoTracking()
                on (liquidacion != null ? (int?)liquidacion.IdCliente : venta.IdCliente) equals (int?)cliente.Id into clientes
            from cliente in clientes.DefaultIfEmpty()
            select new
            {
                comprobante,
                Fecha = liquidacion != null ? liquidacion.FechaHora : venta.FechaHora,
                cliente
            };

        var totalRegistros = await query.CountAsync(cancellationToken);

        var tamanoPagina = Math.Max(1, consulta.TamanoPagina);
        var pagina = Math.Max(1, consulta.Pagina);

        var items = await query
            .OrderByDescending(x => x.Fecha)
            .ThenByDescending(x => x.comprobante.Id)
            .Skip((pagina - 1) * tamanoPagina)
            .Take(tamanoPagina)
            .Select(x => new ComprobanteFiscalDto
            {
                IdComprobante = x.comprobante.Id,
                IdVenta = x.comprobante.IdVenta,
                IdLiquidacion = x.comprobante.IdLiquidacion,
                TipoComprobante = x.comprobante.TipoComprobante,
                PuntoVenta = x.comprobante.PuntoVenta,
                NumeroComprobante = x.comprobante.NumeroComprobante,
                Estado = x.comprobante.Estado,
                Cae = x.comprobante.Cae,
                FechaVtoCae = x.comprobante.FechaVtoCae,
                FechaComprobante = x.comprobante.FechaComprobante,
                ImporteTotal = x.comprobante.ImporteTotal,
                MotivoUltimoError = x.comprobante.MotivoUltimoError,
                CantidadIntentos = x.comprobante.CantidadIntentos,
                FechaUltimoIntento = x.comprobante.FechaUltimoIntento,
                FechaVenta = x.Fecha,
                ClienteNombre = x.cliente != null ? x.cliente.RazonSocialONombre : ConsumidorFinal
            })
            .ToListAsync(cancellationToken);

        return new ComprobantesFiscalesPaginadosDto
        {
            Items = items,
            TotalRegistros = totalRegistros,
            PaginaActual = pagina,
            TamanoPagina = tamanoPagina
        };
    }
}
