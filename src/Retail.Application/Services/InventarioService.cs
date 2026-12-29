using FluentValidation;
using Retail.Application.DTOs.Articulos;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.Services;

namespace Retail.Application.Services;

/// <summary>
/// Implementación de los casos de uso de administración del catálogo de artículos, stock,
/// cálculo reactivo de markup, alertas de inventario y presentaciones derivadas (RF-04, RF-06, RF-08, RF-21).
/// </summary>
public class InventarioService : IInventarioService
{
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IRepository<Categoria> _categoriaRepository;
    private readonly IRepository<Marca> _marcaRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<CrearArticuloDto> _crearArticuloValidator;
    private readonly IValidator<ActualizarArticuloDto> _actualizarArticuloValidator;
    private readonly IValidator<CrearPresentacionDto> _crearPresentacionValidator;
    private readonly IValidator<FraccionarDto> _fraccionarValidator;
    private readonly IValidator<ConsultaArticulosDto> _consultaArticulosValidator;
    private readonly ICatalogoProveedorQueryService _catalogoQueryService;
    private readonly IConfiguracionComercialService _configuracionComercial;
    private readonly IArticuloQueryService? _articuloQueryService;

    public InventarioService(
        IRepository<Articulo> articuloRepository,
        IRepository<Categoria> categoriaRepository,
        IRepository<Marca> marcaRepository,
        IUnitOfWork unitOfWork,
        IValidator<CrearArticuloDto> crearArticuloValidator,
        IValidator<ActualizarArticuloDto> actualizarArticuloValidator,
        IValidator<CrearPresentacionDto> crearPresentacionValidator,
        IValidator<FraccionarDto> fraccionarValidator,
        IValidator<ConsultaArticulosDto> consultaArticulosValidator,
        ICatalogoProveedorQueryService catalogoQueryService,
        IConfiguracionComercialService configuracionComercial,
        IArticuloQueryService? articuloQueryService = null)
    {
        _articuloRepository = articuloRepository ?? throw new ArgumentNullException(nameof(articuloRepository));
        _categoriaRepository = categoriaRepository ?? throw new ArgumentNullException(nameof(categoriaRepository));
        _marcaRepository = marcaRepository ?? throw new ArgumentNullException(nameof(marcaRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _crearArticuloValidator = crearArticuloValidator ?? throw new ArgumentNullException(nameof(crearArticuloValidator));
        _actualizarArticuloValidator = actualizarArticuloValidator ?? throw new ArgumentNullException(nameof(actualizarArticuloValidator));
        _crearPresentacionValidator = crearPresentacionValidator ?? throw new ArgumentNullException(nameof(crearPresentacionValidator));
        _fraccionarValidator = fraccionarValidator ?? throw new ArgumentNullException(nameof(fraccionarValidator));
        _consultaArticulosValidator = consultaArticulosValidator ?? throw new ArgumentNullException(nameof(consultaArticulosValidator));
        _catalogoQueryService = catalogoQueryService ?? throw new ArgumentNullException(nameof(catalogoQueryService));
        _configuracionComercial = configuracionComercial ?? throw new ArgumentNullException(nameof(configuracionComercial));
        _articuloQueryService = articuloQueryService;
    }

    public async Task<ArticulosPaginadosDto> ListarArticulosPaginadosAsync(ConsultaArticulosDto consulta, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(consulta);

        // Sin respaldo en memoria: filtrar el catálogo en C# contradice la Ley 8, y la aplicación siempre registra
        // IArticuloQueryService (los filtros de selección múltiple se resuelven con IN en SQL Server).
        if (_articuloQueryService == null)
        {
            throw new InvalidOperationException("El listado paginado del catálogo requiere IArticuloQueryService.");
        }

        await _consultaArticulosValidator.ValidateAndThrowAsync(consulta, cancellationToken);

        return await _articuloQueryService.ObtenerArticulosPaginadosAsync(consulta, cancellationToken);
    }

    public async Task<IReadOnlyList<ArticuloDto>> ListarArticulosAsync(CancellationToken cancellationToken = default)
    {
        var articulos = await _articuloRepository.ListAllAsync(includeDeleted: false, cancellationToken);
        var categorias = (await _categoriaRepository.ListAllAsync(includeDeleted: false, cancellationToken))
            .ToDictionary(c => c.Id, c => c.NombreCategoria);
        var marcas = (await _marcaRepository.ListAllAsync(includeDeleted: false, cancellationToken))
            .ToDictionary(m => m.Id, m => m.NombreMarca);

        var catalogosIds = articulos
            .Where(a => a.IdCatalogoProveedor.HasValue)
            .Select(a => a.IdCatalogoProveedor!.Value)
            .Distinct()
            .ToList();

        var catalogos = (catalogosIds.Count > 0)
            ? (await _catalogoQueryService.ObtenerPorIdsAsync(catalogosIds, cancellationToken)).ToDictionary(c => c.Id, c => c)
            : new Dictionary<int, CatalogoProveedor>();

        return articulos
            .OrderBy(a => a.Descripcion)
            .Select(a => MapToDto(
                a,
                a.IdCategoria.HasValue ? categorias.GetValueOrDefault(a.IdCategoria.Value) : null,
                a.IdMarca.HasValue ? marcas.GetValueOrDefault(a.IdMarca.Value) : null,
                a.IdCatalogoProveedor.HasValue ? catalogos.GetValueOrDefault(a.IdCatalogoProveedor.Value) : null))
            .ToList();
    }

    public async Task<IReadOnlyList<ArticuloVentaDto>> BuscarArticulosParaVentaAsync(string terminoBusqueda, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(terminoBusqueda))
        {
            var articulosTodos = await _articuloRepository.ListAllAsync(includeDeleted: false, cancellationToken);
            return articulosTodos
                .OrderBy(a => a.Descripcion)
                .Select(MapToVentaDto)
                .ToList();
        }

        var termino = terminoBusqueda.Trim();

        // SQL Server acota por código exacto o por la palabra más larga; el resto de las palabras se exige acá.
        var principal = ReglasBusqueda.Palabras(termino).MaxBy(p => p.Length)!;
        var articulos = await _articuloRepository.FindAsync(
            a => a.CodigoBarras == termino
                || a.CodigosAdicionales.Any(c => c.Codigo == termino)
                || a.Descripcion.Contains(principal),
            includeDeleted: false,
            cancellationToken);

        return articulos
            .Where(a => a.CodigoBarras == termino
                || a.CodigosAdicionales.Any(c => c.Codigo == termino)
                || ReglasBusqueda.Coincide(termino, a.Descripcion))
            .OrderBy(a => ReglasBusqueda.Relevancia(a.Descripcion, termino))
            .ThenBy(a => a.Descripcion)
            .Select(MapToVentaDto)
            .ToList();
    }

    public async Task<ArticuloDto?> ObtenerPorIdAsync(int idArticulo, CancellationToken cancellationToken = default)
    {
        if (idArticulo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idArticulo), "El identificador del artículo debe ser mayor a cero.");
        }

        var articulo = await _articuloRepository.GetByIdAsync(idArticulo, includeDeleted: false, cancellationToken);
        if (articulo == null)
        {
            return null;
        }

        var categoria = articulo.IdCategoria.HasValue
            ? await _categoriaRepository.GetByIdAsync(articulo.IdCategoria.Value, cancellationToken)
            : null;
        var marca = articulo.IdMarca.HasValue
            ? await _marcaRepository.GetByIdAsync(articulo.IdMarca.Value, cancellationToken)
            : null;
        var catalogo = (articulo.IdCatalogoProveedor.HasValue)
            ? await _catalogoQueryService.ObtenerPorIdAsync(articulo.IdCatalogoProveedor.Value, cancellationToken)
            : null;

        return MapToDto(articulo, categoria?.NombreCategoria, marca?.NombreMarca, catalogo);
    }

    public async Task<ArticuloDto?> ObtenerPorCodigoBarrasAsync(string codigoBarras, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(codigoBarras))
        {
            return null;
        }

        var codigo = codigoBarras.Trim();
        var articulos = await _articuloRepository.FindAsync(
            a => a.CodigoBarras == codigo || a.CodigosAdicionales.Any(c => c.Codigo == codigo),
            includeDeleted: false,
            cancellationToken);

        // El principal manda si dos terminales llegaran a cargar el mismo código como principal y como adicional.
        var articulo = articulos.OrderByDescending(a => a.CodigoBarras == codigo).FirstOrDefault();
        if (articulo == null)
        {
            return null;
        }

        var categoria = articulo.IdCategoria.HasValue
            ? await _categoriaRepository.GetByIdAsync(articulo.IdCategoria.Value, cancellationToken)
            : null;
        var marca = articulo.IdMarca.HasValue
            ? await _marcaRepository.GetByIdAsync(articulo.IdMarca.Value, cancellationToken)
            : null;

        return MapToDto(articulo, categoria?.NombreCategoria, marca?.NombreMarca);
    }

    public async Task<IReadOnlyList<FuenteArticuloDto>> ObtenerFuentesDeArticuloAsync(int idArticulo, CancellationToken cancellationToken = default)
    {
        if (idArticulo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idArticulo), "El identificador del artículo debe ser mayor a cero.");
        }

        // Como en el listado paginado, no hay respaldo en memoria: la aplicación siempre registra IArticuloQueryService.
        if (_articuloQueryService == null)
        {
            throw new InvalidOperationException("La consulta de fuentes del artículo requiere IArticuloQueryService.");
        }

        return await _articuloQueryService.ObtenerFuentesAsync(idArticulo, cancellationToken);
    }

    public async Task<ArticuloDto> CrearArticuloAsync(CrearArticuloDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _crearArticuloValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        await ValidarCodigosBarrasUnicosAsync(dto.CodigosAdicionales.Prepend(dto.CodigoBarras), idArticuloExcluido: null, cancellationToken);

        var articulo = new Articulo();
        articulo.ActualizarDatos(
            descripcion: dto.Descripcion,
            idCategoria: dto.IdCategoria,
            idMarca: dto.IdMarca,
            codigoBarras: dto.CodigoBarras,
            costoReposicion: dto.CostoReposicion,
            porcentajeGanancia: dto.PorcentajeGanancia,
            stockActual: dto.StockActual,
            stockMinimo: dto.StockMinimo,
            esServicio: dto.EsServicio,
            redondeo: redondeo,
            precioVenta: dto.EsServicio ? dto.PrecioVenta : null);

        articulo.CambiarAvisoStockBajo(dto.AvisaStockBajo);

        // FE-06: un artículo nuevo nunca es derivado, así que el dominio acepta el tratamiento que elija el alta.
        articulo.CambiarTratamientoIva(dto.TratamientoIva);
        articulo.ReemplazarCodigosAdicionales(dto.CodigosAdicionales);

        try
        {
            await AplicarFuentesDelFormularioAsync(articulo, dto.IdsFuentes, dto.IdCatalogoProveedor, redondeo, cancellationToken);
            FijarPrecioDeProducto(articulo, dto.PrecioVenta);
        }
        catch (DomainException)
        {
            // Los ítems ya cargados apuntan al artículo nuevo por su navegación: la próxima operación del contexto
            // los guardaría y, con ellos, el artículo (Ley 9 de persistencia).
            _unitOfWork.DescartarCambios();
            throw;
        }

        await _articuloRepository.AddAsync(articulo, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            throw TraducirUnicidadDeArticulo(ex, dto.CodigoBarras, esActualizacion: false);
        }

        var categoria = articulo.IdCategoria.HasValue
            ? await _categoriaRepository.GetByIdAsync(articulo.IdCategoria.Value, cancellationToken)
            : null;
        var marca = articulo.IdMarca.HasValue
            ? await _marcaRepository.GetByIdAsync(articulo.IdMarca.Value, cancellationToken)
            : null;
        var catalogo = (articulo.IdCatalogoProveedor.HasValue)
            ? await _catalogoQueryService.ObtenerPorIdAsync(articulo.IdCatalogoProveedor.Value, cancellationToken)
            : null;

        return MapToDto(articulo, categoria?.NombreCategoria, marca?.NombreMarca, catalogo);
    }

    public async Task<ArticuloDto> ActualizarArticuloAsync(ActualizarArticuloDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _actualizarArticuloValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        var articulo = await _articuloRepository.GetByIdWithIncludesAsync(dto.IdArticulo, cancellationToken, a => a.CodigosAdicionales);
        if (articulo == null)
        {
            throw new DomainException($"No se encontró ningún artículo activo con el identificador {dto.IdArticulo}.");
        }

        await ValidarCodigosBarrasUnicosAsync(dto.CodigosAdicionales.Prepend(dto.CodigoBarras), dto.IdArticulo, cancellationToken);

        // Las presentaciones se cargan antes de modificar el artículo: un origen con presentaciones
        // no puede pasar a ser un servicio (RF-21) y, si cambia su costo, hay que propagarlo.
        var presentaciones = articulo.EsDerivado
            ? Array.Empty<Articulo>()
            : await ObtenerPresentacionesAsync(articulo.Id, cancellationToken);
        if (dto.EsServicio && presentaciones.Count > 0)
        {
            throw new DomainException(
                $"El artículo '{articulo.Descripcion}' tiene presentaciones derivadas y no puede convertirse en un servicio.");
        }

        var costoAnterior = articulo.CostoReposicion;

        try
        {
            articulo.ActualizarDatos(
                descripcion: dto.Descripcion,
                idCategoria: dto.IdCategoria,
                idMarca: dto.IdMarca,
                codigoBarras: dto.CodigoBarras,
                costoReposicion: dto.CostoReposicion,
                porcentajeGanancia: dto.PorcentajeGanancia,
                stockActual: dto.StockActual,
                stockMinimo: dto.StockMinimo,
                esServicio: dto.EsServicio,
                redondeo: redondeo,
                precioVenta: dto.EsServicio ? dto.PrecioVenta : null);
            articulo.CambiarAvisoStockBajo(dto.AvisaStockBajo);
            articulo.ReemplazarCodigosAdicionales(dto.CodigosAdicionales);

            // Va después de los datos: si cambia la principal, su costo reemplaza al del formulario (A-2).
            await AplicarFuentesDelFormularioAsync(articulo, dto.IdsFuentes, dto.IdCatalogoProveedor, redondeo, cancellationToken);
            FijarPrecioDeProducto(articulo, dto.PrecioVenta);
        }
        catch (DomainException)
        {
            // El artículo ya cambió en memoria: el contexto vive lo que la pantalla y lo guardaría con la próxima
            // operación (Ley 9 de persistencia).
            _unitOfWork.DescartarCambios();
            throw;
        }

        await _articuloRepository.UpdateAsync(articulo, cancellationToken);
        if (articulo.CostoReposicion != costoAnterior)
        {
            await PropagarCostoAPresentacionesAsync(articulo, presentaciones, redondeo, cancellationToken);
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            throw TraducirUnicidadDeArticulo(ex, dto.CodigoBarras, esActualizacion: true);
        }

        var categoria = articulo.IdCategoria.HasValue
            ? await _categoriaRepository.GetByIdAsync(articulo.IdCategoria.Value, cancellationToken)
            : null;
        var marca = articulo.IdMarca.HasValue
            ? await _marcaRepository.GetByIdAsync(articulo.IdMarca.Value, cancellationToken)
            : null;
        var catalogo = (articulo.IdCatalogoProveedor.HasValue)
            ? await _catalogoQueryService.ObtenerPorIdAsync(articulo.IdCatalogoProveedor.Value, cancellationToken)
            : null;

        return MapToDto(articulo, categoria?.NombreCategoria, marca?.NombreMarca, catalogo);
    }

    public async Task BajaArticuloAsync(int idArticulo, CancellationToken cancellationToken = default)
    {
        if (idArticulo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idArticulo), "El identificador del artículo debe ser mayor a cero.");
        }

        await BajaArticulosAsync([idArticulo], cancellationToken);
    }

    public async Task BajaArticulosAsync(IReadOnlyCollection<int> idsArticulos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idsArticulos);

        var ids = idsArticulos.Distinct().ToList();

        // Primero se comprueba todo el grupo y recién después se modifica: es todo o nada.
        var articulos = new List<Articulo>(ids.Count);
        foreach (var id in ids)
        {
            var articulo = await _articuloRepository.GetByIdWithIncludesAsync(id, cancellationToken, a => a.CodigosAdicionales)
                ?? throw new DomainException($"No se encontró ningún artículo activo con el identificador {id}.");

            // La regla mira a otros artículos, por eso vive acá y no en el Dominio: un origen con presentaciones
            // activas dejaría derivados huérfanos cuyo costo nadie actualiza (RF-21).
            var presentaciones = (await ObtenerPresentacionesAsync(articulo.Id, cancellationToken))
                .Where(p => !ids.Contains(p.Id))
                .ToList();
            if (presentaciones.Count > 0)
            {
                throw new DomainException(
                    $"No se puede dar de baja '{articulo.Descripcion}' porque tiene {presentaciones.Count} presentación(es) derivada(s) activa(s), " +
                    $"por ejemplo '{presentaciones[0].Descripcion}'. Dé de baja primero las presentaciones.");
            }

            articulos.Add(articulo);
        }

        if (articulos.Count == 0)
        {
            return;
        }

        foreach (var articulo in articulos)
        {
            // Sus fuentes quedan libres para volver a incorporarse: atadas a un artículo dado de baja, no podrían
            // vincularse a otro (A-1, J3).
            var fuentes = await _catalogoQueryService.ObtenerFuentesDeArticuloAsync(articulo.Id, cancellationToken);
            foreach (var fuente in fuentes)
            {
                fuente.LiberarArticulo();
            }

            articulo.QuitarFuentePrincipal();
            articulo.MarkAsDeleted();
            await _articuloRepository.UpdateAsync(articulo, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task CambiarCategoriaAsync(
        IReadOnlyCollection<int> idsArticulos,
        int idCategoria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idsArticulos);

        var ids = idsArticulos.Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        if (await _categoriaRepository.GetByIdAsync(idCategoria, includeDeleted: false, cancellationToken) is null)
        {
            throw new DomainException("La categoría elegida no existe o fue dada de baja.");
        }

        var articulos = await _articuloRepository.FindAsync(
            a => ids.Contains(a.Id) && a.IdCategoria != idCategoria,
            includeDeleted: false,
            cancellationToken);
        foreach (var articulo in articulos)
        {
            articulo.CambiarCategoria(idCategoria);
            await _articuloRepository.UpdateAsync(articulo, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AlertaStockDto>> ObtenerAlertasStockMinimoAsync(CancellationToken cancellationToken = default)
    {
        // Push-down: filtra solo productos físicos activos, con aviso y stock actual menor o igual al mínimo
        var articulosCriticos = await _articuloRepository.FindAsync(
            a => !a.EsServicio && a.EstaActivo && a.AvisaStockBajo && a.StockActual <= a.StockMinimo,
            includeDeleted: false,
            cancellationToken);

        return articulosCriticos
            .OrderBy(a => a.StockActual)
            .Select(a => new AlertaStockDto
            {
                IdArticulo = a.Id,
                CodigoBarras = a.CodigoBarras,
                Descripcion = a.Descripcion,
                StockActual = a.StockActual,
                StockMinimo = a.StockMinimo
            })
            .ToList();
    }

    public async Task CambiarAvisoStockBajoAsync(
        IReadOnlyCollection<int> idsArticulos,
        bool avisar,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idsArticulos);

        var ids = idsArticulos.Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var articulos = await _articuloRepository.FindAsync(
            a => ids.Contains(a.Id) && a.AvisaStockBajo != avisar,
            includeDeleted: false,
            cancellationToken);
        foreach (var articulo in articulos)
        {
            articulo.CambiarAvisoStockBajo(avisar);
            await _articuloRepository.UpdateAsync(articulo, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task CambiarEstadoActivoAsync(
        IReadOnlyCollection<int> idsArticulos,
        bool activo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idsArticulos);

        var ids = idsArticulos.Distinct().ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var articulos = await _articuloRepository.FindAsync(
            a => ids.Contains(a.Id) && a.EstaActivo != activo,
            includeDeleted: false,
            cancellationToken);
        foreach (var articulo in articulos)
        {
            articulo.CambiarEstadoActivo(activo);
            await _articuloRepository.UpdateAsync(articulo, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task ActualizarCostoYPrecioAsync(int idArticulo, decimal nuevoCostoReposicion, CancellationToken cancellationToken = default)
    {
        if (idArticulo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idArticulo), "El identificador del artículo debe ser mayor a cero.");
        }

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        var articulo = await _articuloRepository.GetByIdAsync(idArticulo, includeDeleted: false, cancellationToken);
        if (articulo == null)
        {
            throw new DomainException($"No se encontró ningún artículo activo con el identificador {idArticulo}.");
        }

        var costoAnterior = articulo.CostoReposicion;
        articulo.ActualizarCostoYRecalcularPrecio(nuevoCostoReposicion, redondeo);
        await _articuloRepository.UpdateAsync(articulo, cancellationToken);

        if (articulo.CostoReposicion != costoAnterior && !articulo.EsDerivado)
        {
            var presentaciones = await ObtenerPresentacionesAsync(articulo.Id, cancellationToken);
            await PropagarCostoAPresentacionesAsync(articulo, presentaciones, redondeo, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task CambiarTratamientoIvaAsync(int idArticulo, TratamientoIvaEnum tratamiento, CancellationToken cancellationToken = default)
    {
        if (idArticulo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idArticulo), "El identificador del artículo debe ser mayor a cero.");
        }

        var articulo = await _articuloRepository.GetByIdAsync(idArticulo, includeDeleted: false, cancellationToken);
        if (articulo == null)
        {
            throw new DomainException($"No se encontró ningún artículo activo con el identificador {idArticulo}.");
        }

        // El dominio rechaza las presentaciones derivadas (FE-08): el IVA se cambia en el origen.
        articulo.CambiarTratamientoIva(tratamiento);
        await _articuloRepository.UpdateAsync(articulo, cancellationToken);

        // Las presentaciones heredan el tratamiento del origen (FE-08), igual que heredan su costo: un solo SaveChanges.
        var presentaciones = await ObtenerPresentacionesAsync(articulo.Id, cancellationToken);
        foreach (var presentacion in presentaciones)
        {
            presentacion.HeredarTratamientoIvaDe(articulo);
            await _articuloRepository.UpdateAsync(presentacion, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<ArticuloDto> CrearPresentacionAsync(CrearPresentacionDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _crearPresentacionValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        var origen = await _articuloRepository.GetByIdAsync(dto.IdArticuloOrigen, includeDeleted: false, cancellationToken);
        if (origen == null)
        {
            throw new DomainException($"No se encontró ningún artículo activo con el identificador {dto.IdArticuloOrigen}.");
        }

        await ValidarCodigosBarrasUnicosAsync([dto.CodigoBarras], idArticuloExcluido: null, cancellationToken);

        // La presentación hereda la clasificación del origen y arranca sin stock: solo recibe unidades
        // por fraccionamiento. El costo 0 es provisorio: DefinirComoPresentacionDe lo deriva del origen.
        var presentacion = new Articulo();
        presentacion.ActualizarDatos(
            descripcion: dto.Descripcion,
            idCategoria: origen.IdCategoria,
            idMarca: origen.IdMarca,
            codigoBarras: dto.CodigoBarras,
            costoReposicion: 0m,
            porcentajeGanancia: dto.PorcentajeGanancia,
            stockActual: 0,
            stockMinimo: dto.StockMinimo,
            esServicio: false,
            redondeo: redondeo);
        presentacion.DefinirComoPresentacionDe(origen, dto.UnidadesPorOrigen, redondeo);

        if (dto.SilenciarAvisoStockOrigen)
        {
            origen.CambiarAvisoStockBajo(false);
            await _articuloRepository.UpdateAsync(origen, cancellationToken);
        }

        await _articuloRepository.AddAsync(presentacion, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var categoria = presentacion.IdCategoria.HasValue
            ? await _categoriaRepository.GetByIdAsync(presentacion.IdCategoria.Value, cancellationToken)
            : null;
        var marca = presentacion.IdMarca.HasValue
            ? await _marcaRepository.GetByIdAsync(presentacion.IdMarca.Value, cancellationToken)
            : null;

        return MapToDto(presentacion, categoria?.NombreCategoria, marca?.NombreMarca);
    }

    public async Task<int> FraccionarAsync(FraccionarDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _fraccionarValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var derivado = await _articuloRepository.GetByIdAsync(dto.IdArticuloDerivado, includeDeleted: false, cancellationToken);
        if (derivado == null)
        {
            throw new DomainException($"No se encontró ningún artículo activo con el identificador {dto.IdArticuloDerivado}.");
        }

        if (derivado.IdArticuloOrigen is not int idArticuloOrigen)
        {
            throw new DomainException($"El artículo '{derivado.Descripcion}' no es una presentación derivada: no se puede fraccionar.");
        }

        var origen = await _articuloRepository.GetByIdAsync(idArticuloOrigen, includeDeleted: false, cancellationToken);
        if (origen == null)
        {
            throw new DomainException($"El artículo de origen de '{derivado.Descripcion}' fue dado de baja: no se puede fraccionar.");
        }

        var unidadesObtenidas = ServicioFraccionamiento.Fraccionar(origen, derivado, dto.CantidadOrigen);

        // Dos agregados en un único SaveChanges: la transacción implícita de EF Core guarda
        // los dos stocks o ninguno (RF-21). Si falla, la Unit of Work descarta los stocks modificados, que desde el
        // POS comparten el contexto con la venta.
        await _articuloRepository.UpdateAsync(origen, cancellationToken);
        await _articuloRepository.UpdateAsync(derivado, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return unidadesObtenidas;
    }

    public async Task<IReadOnlyList<CategoriaDto>> ListarCategoriasAsync(CancellationToken cancellationToken = default)
    {
        var categorias = await _categoriaRepository.ListAllAsync(includeDeleted: false, cancellationToken);

        return categorias
            .OrderBy(c => c.NombreCategoria)
            .Select(c => new CategoriaDto
            {
                IdCategoria = c.Id,
                NombreCategoria = c.NombreCategoria,
                IdRubro = c.IdRubro
            })
            .ToList();
    }

    public async Task<IReadOnlyList<MarcaDto>> ListarMarcasAsync(CancellationToken cancellationToken = default)
    {
        var marcas = await _marcaRepository.ListAllAsync(includeDeleted: false, cancellationToken);

        return marcas
            .OrderBy(m => m.NombreMarca)
            .Select(m => new MarcaDto
            {
                IdMarca = m.Id,
                NombreMarca = m.NombreMarca
            })
            .ToList();
    }

    /// <summary>
    /// Rechaza los códigos que ya usa otro artículo activo, como principal o como adicional.
    /// <paramref name="idArticuloExcluido"/> es el artículo que se está editando, para que no choque consigo mismo.
    /// </summary>
    private async Task ValidarCodigosBarrasUnicosAsync(
        IEnumerable<string?> codigos,
        int? idArticuloExcluido,
        CancellationToken cancellationToken)
    {
        // El identificador 0 no existe: en un alta no excluye a nadie.
        var idExcluido = idArticuloExcluido ?? 0;

        // Una consulta por código (son muy pocos): así el mensaje dice cuál choca y con qué artículo.
        foreach (var codigo in codigos.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!.Trim()))
        {
            var existentes = await _articuloRepository.FindAsync(
                a => a.Id != idExcluido
                    && (a.CodigoBarras == codigo || a.CodigosAdicionales.Any(c => c.Codigo == codigo)),
                includeDeleted: false,
                cancellationToken);

            if (existentes.Count > 0)
            {
                var aclaracion = existentes[0].EstaActivo ? string.Empty : " (está inactivo: puede reactivarlo desde el catálogo)";
                var quien = idArticuloExcluido.HasValue ? "otro artículo activo" : "un artículo activo";
                throw new DomainException(
                    $"Ya existe {quien} con el código de barras '{codigo}': '{existentes[0].Descripcion}'{aclaracion}.");
            }
        }
    }

    /// <summary>
    /// Traduce el choque de un índice único del artículo entre la comprobación y el guardado (otra terminal ganó de
    /// mano): el del ítem de catálogo principal (RF-05) o el del código de barras (RF-04), con el mismo mensaje que la
    /// comprobación previa.
    /// </summary>
    private static DomainException TraducirUnicidadDeArticulo(RestriccionDeUnicidadException ex, string? codigoBarras, bool esActualizacion)
    {
        if (ex.CorrespondeAIndice("IX_ARTICULOS_id_catalogo_proveedor"))
        {
            return new DomainException(
                "Un ítem de catálogo elegido ya fue vinculado a otro artículo por otra terminal. Vuelva a abrir el formulario e intente de nuevo.",
                ex);
        }

        if (ex.CorrespondeAIndice("IX_ARTICULOS_CODIGOS_BARRAS_codigo"))
        {
            return new DomainException("Uno de los códigos adicionales ya fue cargado en otro artículo por otra terminal.", ex);
        }

        var codigo = codigoBarras?.Trim();
        var mensaje = esActualizacion
            ? $"Ya existe otro artículo activo con el código de barras '{codigo}'."
            : $"Ya existe un artículo activo con el código de barras '{codigo}'.";
        return new DomainException(mensaje, ex);
    }

    private async Task<IReadOnlyList<Articulo>> ObtenerPresentacionesAsync(int idArticuloOrigen, CancellationToken cancellationToken)
    {
        return await _articuloRepository.FindAsync(
            a => a.IdArticuloOrigen == idArticuloOrigen,
            includeDeleted: false,
            cancellationToken);
    }

    /// <summary>
    /// Recalcula el costo y el precio de cada presentación a partir del costo actual del origen (RF-21).
    /// </summary>
    private async Task PropagarCostoAPresentacionesAsync(
        Articulo origen,
        IReadOnlyList<Articulo> presentaciones,
        RedondeoPrecioEnum redondeo,
        CancellationToken cancellationToken)
    {
        foreach (var presentacion in presentaciones)
        {
            presentacion.RecalcularCostoDesdeOrigen(origen.CostoReposicion, redondeo);
            await _articuloRepository.UpdateAsync(presentacion, cancellationToken);
        }
    }

    /// <summary>
    /// Lleva las fuentes del artículo al estado deseado del formulario (Track 4.3, A-19): libera las que ya no figuran,
    /// vincula las nuevas y fija la principal, todo sobre entidades con tracking para un único <c>SaveChanges</c>. Las
    /// reglas las aplica el dominio: un ítem de otro artículo se rechaza (A-1) y la principal toma su costo (A-2).
    /// Con principal, el costo lo fija siempre la principal (aunque no haya cambiado), así que el costo escrito en el
    /// formulario se reemplaza; sin principal, se respeta el costo del formulario.
    /// </summary>
    private async Task AplicarFuentesDelFormularioAsync(
        Articulo articulo,
        IReadOnlyList<int> idsFuentes,
        int? idPrincipal,
        RedondeoPrecioEnum redondeo,
        CancellationToken cancellationToken)
    {
        var actuales = articulo.Id > 0
            ? await _catalogoQueryService.ObtenerFuentesDeArticuloAsync(articulo.Id, cancellationToken)
            : Array.Empty<CatalogoProveedor>();

        foreach (var fuente in actuales.Where(f => !idsFuentes.Contains(f.Id)))
        {
            if (articulo.IdCatalogoProveedor == fuente.Id)
            {
                articulo.QuitarFuentePrincipal();
            }

            fuente.LiberarArticulo();
        }

        var idsNuevas = idsFuentes.Except(actuales.Select(f => f.Id)).ToList();
        var nuevas = idsNuevas.Count > 0
            ? await _catalogoQueryService.ObtenerPorIdsAsync(idsNuevas, cancellationToken)
            : Array.Empty<CatalogoProveedor>();
        var inexistente = idsNuevas.Except(nuevas.Select(f => f.Id)).FirstOrDefault();
        if (inexistente > 0)
        {
            throw new DomainException($"No se encontró el ítem de catálogo con ID {inexistente}.");
        }

        foreach (var nueva in nuevas)
        {
            nueva.AsignarArticulo(articulo);
        }

        if (idPrincipal is not int id)
        {
            articulo.QuitarFuentePrincipal();
            return;
        }

        // El validador garantiza que la principal está entre las fuentes deseadas, y ya son todas fuentes del artículo.
        var principal = actuales.Concat(nuevas).First(f => f.Id == id);
        articulo.MarcarFuentePrincipal(principal, redondeo);
    }

    /// <summary>
    /// Un precio cargado a mano en un producto manda sobre el calculado: se guarda tal cual, sin la política de
    /// redondeo. Va después de aplicar las fuentes porque el costo definitivo lo fija la principal.
    /// </summary>
    private static void FijarPrecioDeProducto(Articulo articulo, decimal? precioManual)
    {
        if (!articulo.EsServicio && precioManual is decimal precio)
        {
            articulo.FijarPrecioVenta(precio);
        }
    }

    private static ArticuloDto MapToDto(
        Articulo articulo,
        string? categoriaNombre,
        string? marcaNombre,
        CatalogoProveedor? catalogo = null)
    {
        return new ArticuloDto
        {
            IdArticulo = articulo.Id,
            CodigoBarras = articulo.CodigoBarras,
            CodigosAdicionales = articulo.CodigosAdicionales.Where(c => !c.IsDeleted).Select(c => c.Codigo).ToList(),
            Descripcion = articulo.Descripcion,
            IdCategoria = articulo.IdCategoria,
            CategoriaNombre = categoriaNombre ?? "Sin categoría",
            IdMarca = articulo.IdMarca,
            MarcaNombre = marcaNombre ?? "Sin marca",
            IdCatalogoProveedor = articulo.IdCatalogoProveedor,
            IdArticuloOrigen = articulo.IdArticuloOrigen,
            UnidadesPorOrigen = articulo.UnidadesPorOrigen,
            ProveedorNombre = catalogo?.Proveedor?.RazonSocial,
            CodigoProveedor = catalogo?.CodigoProveedor,
            DescripcionProveedor = catalogo?.DescripcionProveedor,
            CostoCatalogoProveedor = catalogo?.CostoReposicion,
            CostoReposicion = articulo.CostoReposicion,
            PorcentajeGanancia = articulo.PorcentajeGanancia,
            PrecioVenta = articulo.PrecioVenta,
            StockActual = articulo.StockActual,
            StockMinimo = articulo.StockMinimo,
            AvisaStockBajo = articulo.AvisaStockBajo,
            EstaActivo = articulo.EstaActivo,
            EsServicio = articulo.EsServicio,
            TratamientoIva = articulo.TratamientoIva
        };
    }

    private static ArticuloVentaDto MapToVentaDto(Articulo articulo)
    {
        return new ArticuloVentaDto
        {
            IdArticulo = articulo.Id,
            CodigoBarras = articulo.CodigoBarras,
            Descripcion = articulo.Descripcion,
            PrecioVenta = articulo.PrecioVenta,
            StockActual = articulo.StockActual,
            EsServicio = articulo.EsServicio
        };
    }
}
