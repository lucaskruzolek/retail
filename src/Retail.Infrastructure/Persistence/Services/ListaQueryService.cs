using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Listas;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Consultas de solo lectura sobre listas de artículos (RF-30): búsqueda, orden, paginación y totales se evalúan en
/// SQL Server y se proyectan directamente a DTOs, sin Change Tracker (Ley 8).
/// </summary>
public class ListaQueryService : IListaQueryService
{
    private const string CaracterDeEscape = "\\";

    private readonly RetailDbContext _context;

    public ListaQueryService(RetailDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ListasPaginadosDto> ListarAsync(ConsultaListasDto consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        // Los filtros globales de borrado lógico quedan activos: solo cuentan las listas, los renglones y los artículos
        // vigentes, que es lo que muestra la grilla.
        IQueryable<ListaArticulos> query = _context.Listas.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(consulta.TerminoBusqueda))
        {
            var patron = $"%{EscaparParaLike(consulta.TerminoBusqueda.Trim())}%";

            // La columna nombre tiene collation insensible a acentos y mayúsculas: "musica" encuentra "Música".
            query = query.Where(l => EF.Functions.Like(l.Nombre, patron, CaracterDeEscape));
        }

        var totalRegistros = await query.CountAsync(cancellationToken);

        var tamanoPagina = Math.Max(1, consulta.TamanoPagina);
        var pagina = Math.Max(1, consulta.Pagina);

        // R-2: se pagina antes de proyectar, así los agregados (conteo, suma, ventas) se calculan solo para la página.
        var filas = await query
            .OrderBy(l => l.Nombre)
            .ThenBy(l => l.Id)
            .Skip((pagina - 1) * tamanoPagina)
            .Take(tamanoPagina)
            .Select(l => new
            {
                l.Id,
                l.Nombre,
                l.TipoDescuento,
                l.ValorDescuento,
                CantidadArticulos = l.Renglones
                    .Count(r => r.DeletedAt == null && r.Articulo != null && r.Articulo.DeletedAt == null),
                // Suma de netos por renglón: misma regla que DescuentoComercial.CalcularSobre (DC-04 y DC-05).
                // ROUND de SQL Server aleja el punto medio del cero, igual que el dominio.
                Subtotal = l.Renglones
                    .Where(r => r.DeletedAt == null && r.Articulo != null && r.Articulo.DeletedAt == null)
                    .Select(r => new
                    {
                        Bruto = r.Cantidad * r.Articulo!.PrecioVenta,
                        r.TipoDescuento,
                        r.ValorDescuento
                    })
                    .Sum(x => (decimal?)(x.Bruto - (
                        x.TipoDescuento == null ? 0m
                        : x.TipoDescuento == TipoDescuentoEnum.Monto
                            ? (x.ValorDescuento!.Value > x.Bruto ? x.Bruto : x.ValorDescuento!.Value)
                        : x.ValorDescuento == DescuentoComercial.PorcentajeMaximo ? x.Bruto
                        : Math.Round(x.Bruto * x.ValorDescuento!.Value / 100m, 0) > x.Bruto ? x.Bruto
                        : Math.Round(x.Bruto * x.ValorDescuento!.Value / 100m, 0)))) ?? 0m,
                CantidadVentas = _context.Ventas.Count(v => v.DeletedAt == null && v.IdListaOrigen == l.Id),
                l.FechaModificacion
            })
            .ToListAsync(cancellationToken);

        // El descuento general se aplica sobre la suma ya obtenida, con la regla del dominio.
        var items = filas
            .Select(f => new ListaResumenDto
            {
                IdLista = f.Id,
                Nombre = f.Nombre,
                CantidadArticulos = f.CantidadArticulos,
                TotalEstimado = f.Subtotal - (DescuentoComercial.Desde(f.TipoDescuento, f.ValorDescuento)?.CalcularSobre(f.Subtotal) ?? 0m),
                CantidadVentas = f.CantidadVentas,
                FechaModificacion = f.FechaModificacion
            })
            .ToList();

        return new ListasPaginadosDto
        {
            Items = items,
            TotalRegistros = totalRegistros,
            PaginaActual = pagina,
            TamanoPagina = tamanoPagina
        };
    }

    public async Task<ListaDto?> ObtenerAsync(int idLista, CancellationToken cancellationToken = default)
    {
        // Se ignoran los filtros globales para que un artículo dado de baja siga apareciendo en la lista (marcado como
        // no disponible, L-13); por eso se exige a mano que la lista y los renglones no estén borrados.
        var cabecera = await _context.Listas
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(l => l.Id == idLista && l.DeletedAt == null)
            .Select(l => new
            {
                l.Id,
                l.Nombre,
                l.Observaciones,
                l.FechaModificacion,
                l.TipoDescuento,
                l.ValorDescuento,
                Renglones = l.Renglones
                    .Where(r => r.DeletedAt == null)
                    .OrderBy(r => r.Id)
                    .Select(r => new
                    {
                        r.IdArticulo,
                        r.Articulo!.CodigoBarras,
                        r.Articulo.Descripcion,
                        r.Cantidad,
                        r.Articulo.PrecioVenta,
                        r.TipoDescuento,
                        r.ValorDescuento,
                        EstaDisponible = r.Articulo.DeletedAt == null
                    })
                    .ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (cabecera is null)
        {
            return null;
        }

        // Los importes se calculan al precio de hoy (DC-10): la lista solo guarda tipo y valor.
        var renglones = cabecera.Renglones
            .Select(r =>
            {
                var bruto = r.Cantidad * r.PrecioVenta;
                var monto = DescuentoComercial.Desde(r.TipoDescuento, r.ValorDescuento)?.CalcularSobre(bruto) ?? 0m;

                return new RenglonListaDto
                {
                    IdArticulo = r.IdArticulo,
                    CodigoBarras = r.CodigoBarras,
                    Descripcion = r.Descripcion,
                    Cantidad = r.Cantidad,
                    PrecioActual = r.PrecioVenta,
                    Descuento = DescuentoDto.Desde(r.TipoDescuento, r.ValorDescuento),
                    MontoDescuento = monto,
                    Subtotal = bruto - monto,
                    EstaDisponible = r.EstaDisponible
                };
            })
            .ToList();

        // Solo los renglones disponibles suman al total (L-13).
        var subtotal = renglones.Where(r => r.EstaDisponible).Sum(r => r.Subtotal);
        var descuentoGeneral = DescuentoComercial.Desde(cabecera.TipoDescuento, cabecera.ValorDescuento);
        var montoGeneral = descuentoGeneral?.CalcularSobre(subtotal) ?? 0m;

        return new ListaDto
        {
            IdLista = cabecera.Id,
            Nombre = cabecera.Nombre,
            Observaciones = cabecera.Observaciones,
            FechaModificacion = cabecera.FechaModificacion,
            Renglones = renglones,
            Descuento = DescuentoDto.Desde(descuentoGeneral),
            MontoDescuento = montoGeneral,
            TotalEstimado = subtotal - montoGeneral
        };
    }

    /// <summary>Escapa los comodines de LIKE (%, _, [) y el propio carácter de escape.</summary>
    private static string EscaparParaLike(string texto)
    {
        return texto
            .Replace(CaracterDeEscape, CaracterDeEscape + CaracterDeEscape, StringComparison.Ordinal)
            .Replace("%", CaracterDeEscape + "%", StringComparison.Ordinal)
            .Replace("_", CaracterDeEscape + "_", StringComparison.Ordinal)
            .Replace("[", CaracterDeEscape + "[", StringComparison.Ordinal);
    }
}
