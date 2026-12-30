using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Compras;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Infrastructure.Persistence.Context;

namespace Retail.Infrastructure.Persistence.Services;

/// <summary>
/// Implementación de consultas optimizadas y paginación para el catálogo de artículos con push-down a SQL Server (Ley 8).
/// </summary>
public class ArticuloQueryService : IArticuloQueryService
{
    private readonly RetailDbContext _context;

    public ArticuloQueryService(RetailDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<ArticulosPaginadosDto> ObtenerArticulosPaginadosAsync(
        ConsultaArticulosDto consulta,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        // 1. Agregaciones globales en servidor (Ley 8). El total es el de la vista: artículos activos o inactivos (RF-06).
        bool activos = !consulta.SoloInactivos;
        int totalArticulos = await _context.Articulos.CountAsync(a => a.EstaActivo == activos, cancellationToken);
        int totalAlertasStock = await _context.Articulos.CountAsync(a => !a.EsServicio && a.EstaActivo && a.AvisaStockBajo && a.StockActual <= a.StockMinimo, cancellationToken);

        // 2. Consulta filtrada con proyección y sin tracking (RNF-03)
        IQueryable<Articulo> query = _context.Articulos.AsNoTracking().Where(a => a.EstaActivo == activos);

        if (!string.IsNullOrWhiteSpace(consulta.TerminoBusqueda))
        {
            query = FiltrarPorTexto(query, consulta.TerminoBusqueda);
        }

        // Filtros de selección múltiple: cada lista se traduce a IN (SELECT value FROM OPENJSON(@lista)), un único
        // parámetro sin el tope de 2.100 de SQL Server. Lista vacía = sin filtro.
        if (consulta.IdsCategoria.Count > 0)
        {
            // El filtro por rubro llega como el conjunto de sus categorías (RF-04).
            List<int> idsCategoria = consulta.IdsCategoria.Distinct().ToList();
            query = query.Where(a => a.IdCategoria != null && idsCategoria.Contains(a.IdCategoria.Value));
        }

        if (consulta.IdsMarca.Count > 0)
        {
            List<int> idsMarca = consulta.IdsMarca.Distinct().ToList();
            query = query.Where(a => a.IdMarca != null && idsMarca.Contains(a.IdMarca.Value));
        }

        if (consulta.IdsProveedor.Count > 0)
        {
            query = FiltrarPorDistribuidores(query, consulta.IdsProveedor);
        }

        if (consulta.EstadosStock.Count > 0)
        {
            query = FiltrarPorEstadosDeStock(query, consulta.EstadosStock);
        }

        bool esConsultaFiltrada = !string.IsNullOrWhiteSpace(consulta.TerminoBusqueda) ||
            consulta.IdsCategoria.Count > 0 ||
            consulta.IdsMarca.Count > 0 ||
            consulta.IdsProveedor.Count > 0 ||
            consulta.EstadosStock.Count > 0;

        // 3. Conteo de registros coincidentes (evita consulta COUNT duplicada si no hay filtros)
        int totalRegistros = esConsultaFiltrada
            ? await query.CountAsync(cancellationToken)
            : totalArticulos;

        int tamanoPagina = Math.Max(1, consulta.TamanoPagina);
        int pagina = Math.Max(1, consulta.Pagina);

        // 4. Paginación nativa en SQL Server (OFFSET ... ROWS FETCH NEXT ... ROWS ONLY)
        // El orden y la paginación se aplican sobre ARTICULOS antes de proyectar: los JOIN con categoría, marca y
        // proveedor se resuelven solo para las filas de la página. Id desempata de forma determinista.
        var ordenados = string.IsNullOrWhiteSpace(consulta.TerminoBusqueda)
            ? query.OrderBy(a => a.Descripcion)
            : query.OrdenarPorRelevancia(a => a.Descripcion, consulta.TerminoBusqueda).ThenBy(a => a.Descripcion);

        var items = await ordenados
            .ThenBy(a => a.Id)
            .Skip((pagina - 1) * tamanoPagina)
            .Take(tamanoPagina)
            .Select(a => new ArticuloDto
            {
                IdArticulo = a.Id,
                CodigoBarras = a.CodigoBarras,
                CodigosAdicionales = a.CodigosAdicionales.OrderBy(c => c.Id).Select(c => c.Codigo).ToList(),
                Descripcion = a.Descripcion,
                IdCategoria = a.IdCategoria,
                CategoriaNombre = a.Categoria != null ? a.Categoria.NombreCategoria : "Sin categoría",
                IdMarca = a.IdMarca,
                MarcaNombre = a.Marca != null ? a.Marca.NombreMarca : "Sin marca",
                IdCatalogoProveedor = a.IdCatalogoProveedor,
                IdArticuloOrigen = a.IdArticuloOrigen,
                UnidadesPorOrigen = a.UnidadesPorOrigen,
                ProveedorNombre = a.CatalogoProveedor != null && a.CatalogoProveedor.Proveedor != null
                    ? a.CatalogoProveedor.Proveedor.RazonSocial
                    : null,
                CodigoProveedor = a.CatalogoProveedor != null ? a.CatalogoProveedor.CodigoProveedor : null,
                DescripcionProveedor = a.CatalogoProveedor != null ? a.CatalogoProveedor.DescripcionProveedor : null,
                CostoCatalogoProveedor = a.CatalogoProveedor != null ? a.CatalogoProveedor.CostoReposicion : null,
                // Subconsulta correlacionada, solo para las filas de la página (A-19); el filtro global omite las bajas.
                CantidadFuentes = _context.CatalogosProveedores.Count(c => c.IdArticulo == a.Id),
                // Sin principal se pide a la más barata, con el mismo orden que el combo del modal (costo, id).
                IdFuentePedido = a.IdCatalogoProveedor ?? _context.CatalogosProveedores
                    .Where(c => c.IdArticulo == a.Id)
                    .OrderBy(c => c.CostoReposicion)
                    .ThenBy(c => c.Id)
                    .Select(c => (int?)c.Id)
                    .FirstOrDefault(),
                CostoReposicion = a.CostoReposicion,
                PorcentajeGanancia = a.PorcentajeGanancia,
                PrecioVenta = a.PrecioVenta,
                StockActual = a.StockActual,
                StockMinimo = a.StockMinimo,
                AvisaStockBajo = a.AvisaStockBajo,
                EstaActivo = a.EstaActivo,
                EsServicio = a.EsServicio,
                TratamientoIva = a.TratamientoIva
            })
            .ToListAsync(cancellationToken);

        return new ArticulosPaginadosDto
        {
            Items = items,
            TotalRegistros = totalRegistros,
            TotalArticulos = totalArticulos,
            TotalAlertasStock = totalAlertasStock,
            PaginaActual = pagina,
            TamanoPagina = tamanoPagina
        };
    }

    public async Task<ArticuloVentaDto?> ObtenerParaVentaPorCodigoBarrasAsync(
        string codigoBarras,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(codigoBarras);

        // Primero el principal (caso común, índice único). Los adicionales se buscan solo si no hay, con su propio índice:
        // un OR entre las dos tablas impediría usar cualquiera de los dos.
        return await ProyectarParaVenta(_context.Articulos.Where(a => a.EstaActivo && a.CodigoBarras == codigoBarras))
                .SingleOrDefaultAsync(cancellationToken)
            ?? await ProyectarParaVenta(_context.Articulos.Where(a => a.EstaActivo && a.CodigosAdicionales.Any(c => c.Codigo == codigoBarras)))
                .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ArticuloVentaDto>> BuscarParaVentaAsync(
        string termino,
        int limite,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(termino);

        var query = FiltrarPorTexto(_context.Articulos.Where(a => a.EstaActivo), termino)
            .OrdenarPorRelevancia(a => a.Descripcion, termino)
            .ThenBy(a => a.Descripcion)
            .Take(Math.Max(1, limite));

        return await ProyectarParaVenta(query).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ArticuloVentaDto>> BuscarParaVincularAsync(
        string? termino,
        int limite,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Articulo> query = _context.Articulos;

        if (string.IsNullOrWhiteSpace(termino))
        {
            query = query.OrderBy(a => a.Descripcion).ThenBy(a => a.Id);
        }
        else
        {
            // El código exacto va primero para que el límite nunca lo deje afuera.
            var codigo = termino.Trim();
            query = FiltrarPorTexto(query, termino)
                .OrderBy(a => a.CodigoBarras == codigo || a.CodigosAdicionales.Any(c => c.Codigo == codigo) ? 0 : 1)
                .LuegoPorRelevancia(a => a.Descripcion, termino)
                .ThenBy(a => a.Descripcion)
                .ThenBy(a => a.Id);
        }

        return await ProyectarParaVenta(query.Take(Math.Max(1, limite))).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ArticuloParaCompraDto>> BuscarParaCompraAsync(
        string termino,
        int idProveedor,
        int limite,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(termino);

        // Solo artículos comprables: ni servicios ni presentaciones derivadas (reciben stock por fraccionamiento, RF-21),
        // y solo los que el proveedor vende: un ítem de su catálogo vinculado al artículo (EXISTS en SQL).
        var comprables = _context.Articulos
            .AsNoTracking()
            .Where(a => !a.EsServicio && a.IdArticuloOrigen == null)
            .Where(a => _context.CatalogosProveedores.Any(c => c.IdProveedor == idProveedor && c.IdArticulo == a.Id));

        // Además de la descripción propia, vale cómo llama el proveedor al producto (lo que dice su comprobante).
        var porCatalogo = _context.CatalogosProveedores
            .Where(c => c.IdProveedor == idProveedor)
            .Where(CatalogoProveedorQueryService.CoincideCon(termino))
            .Select(c => c.IdArticulo);

        return await comprables
            .Where(CoincideConTexto(termino).O(a => porCatalogo.Contains(a.Id)))
            .OrdenarPorRelevancia(a => a.Descripcion, termino)
            .ThenBy(a => a.Descripcion)
            .Take(Math.Max(1, limite))
            .Select(a => new ArticuloParaCompraDto
            {
                IdArticulo = a.Id,
                CodigoBarras = a.CodigoBarras,
                Descripcion = a.Descripcion,
                CostoReposicion = a.CostoReposicion,
                PorcentajeGanancia = a.PorcentajeGanancia,
                PrecioVenta = a.PrecioVenta
            })
            .ToListAsync(cancellationToken);
    }

    // Las palabras se buscan en la descripción y la marca; los códigos, contra lo escrito completo: un número suelto
    // ("cuaderno 48") no debe coincidir con cualquier código de barras que lo contenga.
    private static IQueryable<Articulo> FiltrarPorTexto(IQueryable<Articulo> query, string termino)
    {
        return query.Where(CoincideConTexto(termino));
    }

    private static Expression<Func<Articulo, bool>> CoincideConTexto(string termino)
    {
        var codigo = BusquedaSql.PatronContiene(termino.Trim());

        return BusquedaSql
            .Todas<Articulo>(ReglasBusqueda.Palabras(termino), palabra => a =>
                EF.Functions.Like(a.Descripcion, palabra, BusquedaSql.Escape) ||
                (a.Marca != null && EF.Functions.Like(a.Marca.NombreMarca, palabra, BusquedaSql.Escape)))
            .O(a =>
                (a.CodigoBarras != null && EF.Functions.Like(a.CodigoBarras, codigo, BusquedaSql.Escape)) ||
                a.CodigosAdicionales.Any(c => EF.Functions.Like(c.Codigo, codigo, BusquedaSql.Escape)));
    }

    public async Task<IReadOnlyDictionary<string, ArticuloParaCompraDto>> ObtenerParaCompraPorCodigosAsync(
        IReadOnlyCollection<string> codigos,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(codigos);

        var encontrados = await _context.Articulos
            .AsNoTracking()
            .Where(a => !a.EsServicio && a.IdArticuloOrigen == null)
            .Where(a => (a.CodigoBarras != null && codigos.Contains(a.CodigoBarras))
                || a.CodigosAdicionales.Any(c => codigos.Contains(c.Codigo)))
            .Select(a => new
            {
                Articulo = new ArticuloParaCompraDto
                {
                    IdArticulo = a.Id,
                    CodigoBarras = a.CodigoBarras,
                    Descripcion = a.Descripcion,
                    CostoReposicion = a.CostoReposicion,
                    PorcentajeGanancia = a.PorcentajeGanancia,
                    PrecioVenta = a.PrecioVenta
                },
                Adicionales = a.CodigosAdicionales.Select(c => c.Codigo).ToList()
            })
            .ToListAsync(cancellationToken);

        var porCodigo = new Dictionary<string, ArticuloParaCompraDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var encontrado in encontrados)
        {
            foreach (var codigo in encontrado.Adicionales.Append(encontrado.Articulo.CodigoBarras))
            {
                if (codigo is not null && codigos.Contains(codigo, StringComparer.OrdinalIgnoreCase))
                {
                    porCodigo.TryAdd(codigo, encontrado.Articulo);
                }
            }
        }

        return porCodigo;
    }

    public async Task<IReadOnlyList<DisponibilidadArticuloDto>> ObtenerDisponibilidadAsync(
        IReadOnlyCollection<int> idsArticulos,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idsArticulos);

        if (idsArticulos.Count == 0)
        {
            return Array.Empty<DisponibilidadArticuloDto>();
        }

        // Un solo viaje a la base: Contains se traduce con OPENJSON y el origen con un LEFT JOIN. El filtro global
        // de soft delete también se aplica al origen, así que un origen dado de baja llega como nulo.
        return await _context.Articulos
            .AsNoTracking()
            .Where(a => idsArticulos.Contains(a.Id))
            .Select(a => new DisponibilidadArticuloDto
            {
                IdArticulo = a.Id,
                CodigoBarras = a.CodigoBarras,
                Descripcion = a.Descripcion,
                PrecioVenta = a.PrecioVenta,
                StockActual = a.StockActual,
                EsServicio = a.EsServicio,
                IdArticuloOrigen = a.IdArticuloOrigen,
                DescripcionOrigen = a.ArticuloOrigen != null ? a.ArticuloOrigen.Descripcion : null,
                UnidadesPorOrigen = a.UnidadesPorOrigen,
                StockOrigen = a.ArticuloOrigen != null ? a.ArticuloOrigen.StockActual : null
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<FuenteArticuloDto>> ObtenerFuentesAsync(int idArticulo, CancellationToken cancellationToken = default)
    {
        // Proyección sin tracking (Ley 8): el formulario solo muestra las fuentes; al guardar, el servicio las vuelve a
        // leer con tracking para modificarlas (A-19).
        return await _context.CatalogosProveedores
            .AsNoTracking()
            .Where(c => c.IdArticulo == idArticulo)
            .OrderBy(c => c.CostoReposicion)
            .ThenBy(c => c.Id)
            .Select(c => new FuenteArticuloDto
            {
                IdCatalogoProveedor = c.Id,
                IdProveedor = c.IdProveedor,
                RazonSocialProveedor = c.Proveedor!.RazonSocial,
                CodigoProveedor = c.CodigoProveedor,
                Descripcion = c.DescripcionProveedor,
                CostoActual = c.CostoReposicion,
                FechaActualizacion = c.FechaActualizacion,
                EsPrincipal = c.Articulo != null && c.Articulo.IdCatalogoProveedor == c.Id
            })
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Proyección de solo lectura para el mostrador: SQL Server devuelve solo las columnas del DTO y el ChangeTracker
    /// no registra ninguna entidad (Ley 8, Ley 9 de persistencia).
    /// </summary>
    private static IQueryable<ArticuloVentaDto> ProyectarParaVenta(IQueryable<Articulo> query)
    {
        return query
            .AsNoTracking()
            .Select(a => new ArticuloVentaDto
            {
                IdArticulo = a.Id,
                CodigoBarras = a.CodigoBarras,
                Descripcion = a.Descripcion,
                PrecioVenta = a.PrecioVenta,
                StockActual = a.StockActual,
                EsServicio = a.EsServicio
            });
    }

    /// <summary>
    /// Distribuidores elegidos combinados con O. Cuenta cualquier fuente del artículo (no solo la principal) o, en una
    /// presentación derivada, las de su artículo origen, que es por donde se compra (Track 4.3, K5; RF-21).
    /// <see cref="ConsultaArticulosDto.IdProveedorManual"/> admite además los artículos sin ninguna fuente.
    /// </summary>
    private IQueryable<Articulo> FiltrarPorDistribuidores(IQueryable<Articulo> query, IReadOnlyList<int> idsProveedor)
    {
        bool incluirManuales = idsProveedor.Contains(ConsultaArticulosDto.IdProveedorManual);
        List<int> idsReales = idsProveedor.Where(id => id > 0).Distinct().ToList();

        // Se arma solo la condición que hace falta, sobre los ids de artículo que tienen fuente: con las dos alternativas
        // siempre presentes, SQL Server consultaba el catálogo completo una vez por artículo, también para la que no se pidió.
        var fuentes = _context.CatalogosProveedores.Where(c => c.IdArticulo != null);
        var conFuente = fuentes.Select(c => c.IdArticulo);
        var delDistribuidor = fuentes.Where(c => idsReales.Contains(c.IdProveedor)).Select(c => c.IdArticulo);

        if (!incluirManuales)
        {
            return query.Where(a => delDistribuidor.Contains(a.IdArticuloOrigen ?? a.Id));
        }

        return idsReales.Count == 0
            ? query.Where(a => !conFuente.Contains(a.IdArticuloOrigen ?? a.Id))
            : query.Where(a => !conFuente.Contains(a.IdArticuloOrigen ?? a.Id)
                || delDistribuidor.Contains(a.IdArticuloOrigen ?? a.Id));
    }

    /// <summary>
    /// Estados de stock elegidos combinados con O. Los estados son disjuntos (ver <see cref="FiltroStockArticuloEnum"/>)
    /// y los servicios, que no llevan stock, quedan afuera. Cada estado elegido llega a SQL como un parámetro booleano:
    /// la condición es una sola y el plan de ejecución se reutiliza para cualquier combinación.
    /// </summary>
    private static IQueryable<Articulo> FiltrarPorEstadosDeStock(IQueryable<Articulo> query, IReadOnlyList<FiltroStockArticuloEnum> estados)
    {
        bool sinStock = estados.Contains(FiltroStockArticuloEnum.SinStock);
        bool stockBajo = estados.Contains(FiltroStockArticuloEnum.StockBajo);
        bool conStock = estados.Contains(FiltroStockArticuloEnum.ConStock);
        bool sinAviso = estados.Contains(FiltroStockArticuloEnum.SinAviso);

        return query.Where(a => !a.EsServicio && (
            (sinAviso && !a.AvisaStockBajo) ||
            (sinStock && a.AvisaStockBajo && a.StockActual <= 0) ||
            (stockBajo && a.AvisaStockBajo && a.StockActual > 0 && a.StockActual <= a.StockMinimo) ||
            (conStock && a.AvisaStockBajo && a.StockActual > 0 && a.StockActual > a.StockMinimo)));
    }
}
