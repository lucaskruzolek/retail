using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Listado de la pantalla Ventas (IU-15, VF-19): cada venta con el estado de su comprobante fiscal. El comprobante
/// referencia a la venta solo por identidad (FE-16) y es opcional, así que se resuelve con un <c>LEFT JOIN</c>: una
/// venta sin fila de comprobante es «No facturada». Filtro (incluido el de estado), orden y paginado se evalúan en SQL
/// Server y se proyectan sin Change Tracker (Ley 8). Las ventas dadas de baja quedan fuera por el filtro global.
/// Una venta liquidada muestra la factura de su liquidación (RF-39).
/// </summary>
public class VentaQueryService : IVentaQueryService
{
    private const string ConsumidorFinal = "Consumidor Final";

    private readonly RetailDbContext _context;
    private readonly TimeProvider _reloj;

    public VentaQueryService(RetailDbContext context, TimeProvider? reloj = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _reloj = reloj ?? TimeProvider.System;
    }

    public async Task<VentasPaginadasDto> ListarAsync(ConsultaVentasDto consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        var query =
            from venta in _context.Ventas.AsNoTracking()
            join comprobante in _context.ComprobantesFiscales.AsNoTracking() on (int?)venta.Id equals comprobante.IdVenta into comprobantes
            from comprobante in comprobantes.DefaultIfEmpty()
            join liquidada in _context.VentasLiquidadas.AsNoTracking().Where(l => !l.SoloCobro)
                on venta.Id equals liquidada.IdVenta into liquidadas
            from liquidada in liquidadas.DefaultIfEmpty()
            join conjunta in _context.ComprobantesFiscales.AsNoTracking()
                on (int?)liquidada.IdLiquidacion equals conjunta.IdLiquidacion into conjuntas
            from conjunta in conjuntas.DefaultIfEmpty()
            join cliente in _context.Clientes.AsNoTracking() on venta.IdCliente equals cliente.Id into clientes
            from cliente in clientes.DefaultIfEmpty()
            select new { venta, comprobante, liquidada, conjunta, cliente };

        if (consulta.IdTurno is int idTurno)
        {
            query = query.Where(x => x.venta.IdTurno == idTurno);
        }

        if (consulta.IdCliente is int idCliente)
        {
            query = query.Where(x => x.venta.IdCliente == idCliente);
        }

        if (consulta.NumeroVenta is int numeroVenta)
        {
            query = query.Where(x => x.venta.Id == numeroVenta);
        }

        // La fecha se guarda en UTC; el filtro es por día local, así que cada día se traduce a un intervalo UTC.
        if (consulta.Desde is DateOnly desde)
        {
            var desdeUtc = InicioDeDiaEnUtc(desde);
            query = query.Where(x => x.venta.FechaHora >= desdeUtc);
        }

        if (consulta.Hasta is DateOnly hasta)
        {
            var hastaExclusivoUtc = InicioDeDiaEnUtc(hasta.AddDays(1));
            query = query.Where(x => x.venta.FechaHora < hastaExclusivoUtc);
        }

        // «No facturada» es la ausencia de comprobante (comprobante IS NULL en el LEFT JOIN); el resto de los estados
        // se corresponde uno a uno con el del comprobante. Sin estados pedidos no se filtra (R-4: todo en SQL).
        if (consulta.Estados.Count > 0)
        {
            var incluyeNoFacturadas = consulta.Estados.Contains(EstadoFiscalVentaEnum.NoFacturada);
            var estadosDeComprobante = consulta.Estados
                .Where(e => e != EstadoFiscalVentaEnum.NoFacturada)
                .Select(TraducirAEstadoDeComprobante)
                .ToList();

            query = incluyeNoFacturadas
                ? query.Where(x => (x.comprobante == null && x.conjunta == null)
                    || (x.comprobante != null && estadosDeComprobante.Contains(x.comprobante.Estado))
                    || (x.conjunta != null && estadosDeComprobante.Contains(x.conjunta.Estado)))
                : query.Where(x => (x.comprobante != null && estadosDeComprobante.Contains(x.comprobante.Estado))
                    || (x.conjunta != null && estadosDeComprobante.Contains(x.conjunta.Estado)));
        }

        var total = await query.CountAsync(cancellationToken);

        var tamanoPagina = Math.Max(1, consulta.TamanoPagina);
        var pagina = Math.Max(1, consulta.Pagina);

        var filas = await query
            .OrderByDescending(x => x.venta.FechaHora)
            .ThenByDescending(x => x.venta.Id)
            .Skip((pagina - 1) * tamanoPagina)
            .Take(tamanoPagina)
            .Select(x => new
            {
                IdVenta = x.venta.Id,
                Fecha = x.venta.FechaHora,
                Cliente = x.cliente != null ? x.cliente.RazonSocialONombre : ConsumidorFinal,
                x.venta.Total,
                x.venta.IdTurno,
                IdLiquidacion = x.liquidada != null ? (int?)x.liquidada.IdLiquidacion : null,
                Comprobante = x.comprobante == null ? null : new ComprobanteDeFila(
                    x.comprobante.Estado, x.comprobante.TipoComprobante, x.comprobante.PuntoVenta, x.comprobante.NumeroComprobante, x.comprobante.Cae),
                Conjunta = x.conjunta == null ? null : new ComprobanteDeFila(
                    x.conjunta.Estado, x.conjunta.TipoComprobante, x.conjunta.PuntoVenta, x.conjunta.NumeroComprobante, x.conjunta.Cae)
            })
            .ToListAsync(cancellationToken);

        var mediosPorVenta = await CargarMediosAsync(filas.Select(f => f.IdVenta).ToList(), cancellationToken);

        var items = filas
            .Select(f => (Fila: f, Comprobante: f.Comprobante ?? f.Conjunta))
            .Select(x => new VentaFilaDto
            {
                IdVenta = x.Fila.IdVenta,
                IdLiquidacion = x.Fila.IdLiquidacion,
                Fecha = x.Fila.Fecha,
                Cliente = x.Fila.Cliente,
                Total = x.Fila.Total,
                Medios = mediosPorVenta.GetValueOrDefault(x.Fila.IdVenta) ?? [],
                EstadoFiscal = TraducirEstado(x.Comprobante?.Estado),
                TipoComprobante = x.Comprobante?.Tipo,
                NumeroComprobanteFormateado = x.Comprobante is { Numero: int numero } comprobante
                    ? $"{comprobante.PuntoVenta:D5}-{numero:D8}"
                    : null,
                Cae = x.Comprobante?.Cae,
                IdTurno = x.Fila.IdTurno
            })
            .ToList();

        return new VentasPaginadasDto
        {
            Items = items,
            Total = total,
            Pagina = pagina,
            TamanoPagina = tamanoPagina
        };
    }

    /// <summary>Datos de la factura que muestra la fila, sea la propia o la de su liquidación.</summary>
    private sealed record ComprobanteDeFila(
        EstadoComprobanteFiscalEnum Estado,
        TipoComprobanteFiscalEnum Tipo,
        int PuntoVenta,
        int? Numero,
        string? Cae);

    private static EstadoFiscalVentaEnum TraducirEstado(EstadoComprobanteFiscalEnum? estado)
    {
        return estado switch
        {
            null => EstadoFiscalVentaEnum.NoFacturada,
            EstadoComprobanteFiscalEnum.PendienteDeEmision => EstadoFiscalVentaEnum.Pendiente,
            EstadoComprobanteFiscalEnum.Incierto => EstadoFiscalVentaEnum.Incierta,
            EstadoComprobanteFiscalEnum.Rechazado => EstadoFiscalVentaEnum.Rechazada,
            EstadoComprobanteFiscalEnum.Autorizado => EstadoFiscalVentaEnum.Autorizada,
            _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, "Estado de comprobante desconocido.")
        };
    }

    private static EstadoComprobanteFiscalEnum TraducirAEstadoDeComprobante(EstadoFiscalVentaEnum estado)
    {
        return estado switch
        {
            EstadoFiscalVentaEnum.Pendiente => EstadoComprobanteFiscalEnum.PendienteDeEmision,
            EstadoFiscalVentaEnum.Incierta => EstadoComprobanteFiscalEnum.Incierto,
            EstadoFiscalVentaEnum.Rechazada => EstadoComprobanteFiscalEnum.Rechazado,
            EstadoFiscalVentaEnum.Autorizada => EstadoComprobanteFiscalEnum.Autorizado,
            _ => throw new ArgumentOutOfRangeException(nameof(estado), estado, "Estado fiscal sin comprobante asociado.")
        };
    }

    private DateTime InicioDeDiaEnUtc(DateOnly dia)
    {
        var inicioLocal = DateTime.SpecifyKind(dia.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(inicioLocal, _reloj.LocalTimeZone);
    }

    /// <summary>Medios de pago distintos de las ventas de la página: una consulta acotada por sus identificadores.</summary>
    private async Task<Dictionary<int, IReadOnlyList<MedioPagoEnum>>> CargarMediosAsync(
        List<int> idsVenta,
        CancellationToken cancellationToken)
    {
        if (idsVenta.Count == 0)
        {
            return [];
        }

        var pagos = await _context.PagosVenta
            .AsNoTracking()
            .Where(p => idsVenta.Contains(p.IdVenta))
            .Select(p => new { p.IdVenta, p.MedioPago })
            .Distinct()
            .ToListAsync(cancellationToken);

        return pagos
            .GroupBy(p => p.IdVenta)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<MedioPagoEnum>)g.Select(p => p.MedioPago).OrderBy(m => m).ToList());
    }
}
