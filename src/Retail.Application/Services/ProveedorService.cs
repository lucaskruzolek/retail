using System.Diagnostics;
using FluentValidation;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services.Clasificacion;
using Retail.Domain.Common;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Application.Services;

/// <summary>
/// Implementación de los casos de uso para gestión de proveedores e importación masiva de catálogos (RF-05, RF-07, RNF-02, RNF-03).
/// </summary>
public class ProveedorService : IProveedorService
{
    // Los límites de la planilla son los de la columna: los define la entidad.
    private const int LongitudMaximaCodigo = CatalogoProveedor.LongitudMaximaCodigo;
    private const int LongitudMaximaDescripcion = CatalogoProveedor.LongitudMaximaDescripcion;

    private readonly IRepository<Proveedor> _proveedorRepository;
    private readonly ICatalogoProveedorQueryService _catalogoQueryService;
    private readonly IRepository<Articulo> _articuloRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IExcelCatalogParser _excelCatalogParser;
    private readonly IValidator<CrearProveedorDto> _crearProveedorValidator;
    private readonly IValidator<ActualizarProveedorDto> _actualizarProveedorValidator;
    private readonly IValidator<MapeoColumnasDto> _mapeoColumnasValidator;
    private readonly IValidator<IncorporarCatalogoArticulosDto> _incorporarArticulosValidator;
    private readonly IValidator<ConsultaCatalogoProveedorDto> _consultaCatalogoValidator;
    private readonly IValidator<CrearItemCatalogoDto> _crearItemCatalogoValidator;
    private readonly IConfiguracionComercialService _configuracionComercial;
    private readonly IDiccionariosClasificacionQueryService _diccionarios;

    public ProveedorService(
        IRepository<Proveedor> proveedorRepository,
        ICatalogoProveedorQueryService catalogoQueryService,
        IRepository<Articulo> articuloRepository,
        IUnitOfWork unitOfWork,
        IExcelCatalogParser excelCatalogParser,
        IValidator<CrearProveedorDto> crearProveedorValidator,
        IValidator<ActualizarProveedorDto> actualizarProveedorValidator,
        IValidator<MapeoColumnasDto> mapeoColumnasValidator,
        IValidator<IncorporarCatalogoArticulosDto> incorporarArticulosValidator,
        IValidator<ConsultaCatalogoProveedorDto> consultaCatalogoValidator,
        IValidator<CrearItemCatalogoDto> crearItemCatalogoValidator,
        IConfiguracionComercialService configuracionComercial,
        IDiccionariosClasificacionQueryService diccionarios)
    {
        _proveedorRepository = proveedorRepository ?? throw new ArgumentNullException(nameof(proveedorRepository));
        _catalogoQueryService = catalogoQueryService ?? throw new ArgumentNullException(nameof(catalogoQueryService));
        _articuloRepository = articuloRepository ?? throw new ArgumentNullException(nameof(articuloRepository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _excelCatalogParser = excelCatalogParser ?? throw new ArgumentNullException(nameof(excelCatalogParser));
        _crearProveedorValidator = crearProveedorValidator ?? throw new ArgumentNullException(nameof(crearProveedorValidator));
        _actualizarProveedorValidator = actualizarProveedorValidator ?? throw new ArgumentNullException(nameof(actualizarProveedorValidator));
        _mapeoColumnasValidator = mapeoColumnasValidator ?? throw new ArgumentNullException(nameof(mapeoColumnasValidator));
        _incorporarArticulosValidator = incorporarArticulosValidator ?? throw new ArgumentNullException(nameof(incorporarArticulosValidator));
        _consultaCatalogoValidator = consultaCatalogoValidator ?? throw new ArgumentNullException(nameof(consultaCatalogoValidator));
        _crearItemCatalogoValidator = crearItemCatalogoValidator ?? throw new ArgumentNullException(nameof(crearItemCatalogoValidator));
        _configuracionComercial = configuracionComercial ?? throw new ArgumentNullException(nameof(configuracionComercial));
        _diccionarios = diccionarios ?? throw new ArgumentNullException(nameof(diccionarios));
    }

    public async Task<IReadOnlyList<ProveedorDto>> ListarProveedoresAsync(CancellationToken cancellationToken = default)
    {
        var proveedores = await _proveedorRepository.ListAllAsync(includeDeleted: false, cancellationToken);

        return proveedores
            .OrderBy(p => p.RazonSocial)
            .Select(p => new ProveedorDto
            {
                IdProveedor = p.Id,
                RazonSocial = p.RazonSocial,
                Cuit = p.Cuit,
                Telefono = p.Telefono,
                Email = p.Email,
                RecargoFacturaPorcentaje = p.RecargoFacturaPorcentaje,
                ClasificaCatalogo = p.ClasificaCatalogo,
                FormatoPlanilla = FormatoPlanillaDto.Desde(p.FormatoPlanilla)
            })
            .ToList();
    }

    public async Task<ProveedorDto?> ObtenerPorIdAsync(int idProveedor, CancellationToken cancellationToken = default)
    {
        var proveedor = await _proveedorRepository.GetByIdAsync(idProveedor, includeDeleted: false, cancellationToken);
        if (proveedor == null) return null;

        return new ProveedorDto
        {
            IdProveedor = proveedor.Id,
            RazonSocial = proveedor.RazonSocial,
            Cuit = proveedor.Cuit,
            Telefono = proveedor.Telefono,
            Email = proveedor.Email,
            RecargoFacturaPorcentaje = proveedor.RecargoFacturaPorcentaje,
            ClasificaCatalogo = proveedor.ClasificaCatalogo,
            FormatoPlanilla = FormatoPlanillaDto.Desde(proveedor.FormatoPlanilla)
        };
    }

    public async Task<ProveedorDto> CrearProveedorAsync(CrearProveedorDto dto, CancellationToken cancellationToken = default)
    {
        await _crearProveedorValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // El CUIT se guarda siempre como 11 dígitos, así que basta una comparación con la forma canónica. Antes
        // se guardaba tal como se escribía y "20-12345678-6" no coincidía con "20123456786" (P-1).
        string cuitNormalizado = ReglasDocumento.Normalizar(TipoDocumentoEnum.Cuit, dto.Cuit);
        var existentes = await _proveedorRepository.FindAsync(
            p => p.Cuit == cuitNormalizado,
            includeDeleted: false,
            cancellationToken);

        if (existentes.Count > 0)
        {
            throw new DomainException($"Ya existe un proveedor activo registrado con el CUIT {cuitNormalizado}.");
        }

        var proveedor = Proveedor.Crear(dto.RazonSocial, dto.Cuit, dto.Telefono, dto.Email, dto.RecargoFacturaPorcentaje);

        await _proveedorRepository.AddAsync(proveedor, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            // Otra terminal dio de alta el mismo CUIT entre la comprobación y el guardado: el índice único es la
            // garantía final.
            throw new DomainException($"Ya existe un proveedor activo registrado con el CUIT {cuitNormalizado}.", ex);
        }

        return new ProveedorDto
        {
            IdProveedor = proveedor.Id,
            RazonSocial = proveedor.RazonSocial,
            Cuit = proveedor.Cuit,
            Telefono = proveedor.Telefono,
            Email = proveedor.Email,
            RecargoFacturaPorcentaje = proveedor.RecargoFacturaPorcentaje
        };
    }

    public async Task ActualizarProveedorAsync(ActualizarProveedorDto dto, CancellationToken cancellationToken = default)
    {
        await _actualizarProveedorValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var proveedor = await _proveedorRepository.GetByIdAsync(dto.IdProveedor, includeDeleted: false, cancellationToken);
        if (proveedor == null)
        {
            throw new DomainException($"No se encontró el proveedor con ID {dto.IdProveedor}.");
        }

        string cuitNormalizado = ReglasDocumento.Normalizar(TipoDocumentoEnum.Cuit, dto.Cuit);
        var existentes = await _proveedorRepository.FindAsync(
            p => p.Cuit == cuitNormalizado && p.Id != dto.IdProveedor,
            includeDeleted: false,
            cancellationToken);

        if (existentes.Count > 0)
        {
            throw new DomainException($"Ya existe otro proveedor activo registrado con el CUIT {cuitNormalizado}.");
        }

        proveedor.ActualizarDatos(dto.RazonSocial, dto.Cuit, dto.Telefono, dto.Email, dto.RecargoFacturaPorcentaje);

        await _proveedorRepository.UpdateAsync(proveedor, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            throw new DomainException($"Ya existe otro proveedor activo registrado con el CUIT {cuitNormalizado}.", ex);
        }
    }

    public async Task BajaProveedorAsync(int idProveedor, CancellationToken cancellationToken = default)
    {
        var proveedor = await _proveedorRepository.GetByIdAsync(idProveedor, includeDeleted: false, cancellationToken);
        if (proveedor == null)
        {
            throw new DomainException($"No se encontró el proveedor con ID {idProveedor}.");
        }

        proveedor.MarkAsDeleted();
        await _proveedorRepository.UpdateAsync(proveedor, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<ResultadoImportacionDto> ImportarPlanillaProveedorAsync(
        Stream archivoStream,
        MapeoColumnasDto mapeo,
        IProgress<int>? progreso = null,
        CancellationToken cancellationToken = default)
    {
        await _mapeoColumnasValidator.ValidateAndThrowAsync(mapeo, cancellationToken);

        var proveedor = await _proveedorRepository.GetByIdAsync(mapeo.IdProveedor, includeDeleted: false, cancellationToken);
        if (proveedor == null)
        {
            throw new DomainException($"No se encontró el proveedor con ID {mapeo.IdProveedor}.");
        }

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        // La preferencia viaja con la importación y se guarda en la misma unidad de trabajo que las filas (M-75).
        proveedor.ConfigurarClasificacionDelCatalogo(mapeo.ClasificarCatalogo);

        // El formato de la planilla se recuerda en la misma unidad de trabajo: si el parseo falla, no se guarda (FP-4).
        proveedor.RecordarFormatoPlanilla(FormatoPlanilla.Crear(
            mapeo.ColumnaCodigo,
            mapeo.ColumnaDescripcion,
            mapeo.ColumnaPrecioCosto,
            mapeo.ColumnaCodigoBarras,
            mapeo.ColumnaRubro,
            mapeo.ColumnaCategoria,
            mapeo.ColumnaMarca,
            mapeo.FilaEncabezado));
        await _proveedorRepository.UpdateAsync(proveedor, cancellationToken);

        var cronometro = Stopwatch.StartNew();

        var parseo = await _excelCatalogParser.ParsearCatalogoAsync(archivoStream, mapeo, progreso, cancellationToken);

        // Q2: solo los artículos con hilo a un renglón de ESTE proveedor (H-14). SQL Server lo resuelve con
        // un JOIN por la FK y un único parámetro escalar, sin enviar listas de IDs.
        var articulosLocales = await _articuloRepository.FindAsync(
            a => a.CatalogoProveedor != null && a.CatalogoProveedor.IdProveedor == mapeo.IdProveedor,
            includeDeleted: false,
            cancellationToken);
        var articulosPorCatalogo = articulosLocales.ToLookup(a => a.IdCatalogoProveedor!.Value);

        // Q3: las presentaciones derivadas de esos artículos (RF-21). No tienen catálogo propio, así que se
        // llega a ellas por la navegación al origen: otro JOIN con el mismo parámetro escalar, sin listas.
        var presentaciones = await _articuloRepository.FindAsync(
            a => a.ArticuloOrigen != null
                && a.ArticuloOrigen.CatalogoProveedor != null
                && a.ArticuloOrigen.CatalogoProveedor.IdProveedor == mapeo.IdProveedor,
            includeDeleted: false,
            cancellationToken);
        var presentacionesPorOrigen = presentaciones.ToLookup(a => a.IdArticuloOrigen);

        // Las filas que el parser no pudo interpretar también son errores que el usuario debe ver (H-03).
        var erroresDetalle = new List<string>(parseo.FilasDescartadas);
        var filasValidas = FiltrarFilasValidas(parseo.Items, erroresDetalle);

        var codigos = filasValidas.Select(f => f.CodigoProveedor);
        var mapCatalogosExactos = await _catalogoQueryService.ObtenerMapaPorCodigosProveedorAsync(mapeo.IdProveedor, codigos, cancellationToken);
        var mapCatalogos = new Dictionary<string, CatalogoProveedor>(StringComparer.OrdinalIgnoreCase);
        foreach (var (codigo, catalogo) in mapCatalogosExactos)
        {
            mapCatalogos.TryAdd(codigo.Trim(), catalogo);
        }

        int filasProcesadas = 0;
        var nuevos = new List<ItemNuevoImportadoDto>();
        var cambiosDePrecio = new List<CambioPrecioImportadoDto>();

        try
        {
            foreach (var item in filasValidas)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Una fila que falla no queda a medias: ActualizarPrecio valida antes de asignar y, si pasa, el
                // precio es positivo, así que ni el artículo (H-08) ni sus presentaciones derivadas pueden fallar
                // después. Si el Dominio agregara una regla que sí pudiera fallar ahí, habría que validar la fila
                // completa antes de modificar el catálogo.
                try
                {
                    if (mapCatalogos.TryGetValue(item.CodigoProveedor, out var catalogoExistente))
                    {
                        catalogoExistente.ActualizarPrecio(
                            item.PrecioCosto,
                            item.Descripcion,
                            item.CodigoBarras,
                            item.RubroProveedor,
                            item.CategoriaProveedor,
                            item.MarcaProveedor);
                        await _catalogoQueryService.ActualizarAsync(catalogoExistente, cancellationToken);

                        foreach (var articuloAsociado in articulosPorCatalogo[catalogoExistente.Id])
                        {
                            // Solo cuenta como precio actualizado si el costo del artículo realmente cambia (H-16).
                            if (articuloAsociado.CostoReposicion == item.PrecioCosto)
                            {
                                continue;
                            }

                            var costoAnterior = articuloAsociado.CostoReposicion;
                            var precioAnterior = articuloAsociado.PrecioVenta;
                            articuloAsociado.ActualizarCostoYRecalcularPrecio(item.PrecioCosto, redondeo);
                            await _articuloRepository.UpdateAsync(articuloAsociado, cancellationToken);
                            cambiosDePrecio.Add(CrearCambioDePrecio(
                                catalogoExistente.CodigoProveedor, articuloAsociado, costoAnterior, precioAnterior));

                            // El nuevo costo se propaga a las presentaciones; cada una cuenta solo si su costo cambia,
                            // porque el redondeo puede dejar igual el costo unitario (H-16, RF-21).
                            foreach (var presentacion in presentacionesPorOrigen[articuloAsociado.Id])
                            {
                                var costoAnteriorPresentacion = presentacion.CostoReposicion;
                                var precioAnteriorPresentacion = presentacion.PrecioVenta;
                                presentacion.RecalcularCostoDesdeOrigen(articuloAsociado.CostoReposicion, redondeo);
                                if (presentacion.CostoReposicion == costoAnteriorPresentacion)
                                {
                                    continue;
                                }

                                await _articuloRepository.UpdateAsync(presentacion, cancellationToken);
                                cambiosDePrecio.Add(CrearCambioDePrecio(
                                    catalogoExistente.CodigoProveedor, presentacion, costoAnteriorPresentacion, precioAnteriorPresentacion));
                            }
                        }
                    }
                    else
                    {
                        // La fábrica valida todo antes de construir: si un dato es inválido, la fila se informa y el
                        // ítem no se crea.
                        var nuevoCatalogo = CatalogoProveedor.Crear(
                            mapeo.IdProveedor,
                            item.CodigoProveedor,
                            item.Descripcion,
                            item.PrecioCosto,
                            item.CodigoBarras,
                            item.RubroProveedor,
                            item.CategoriaProveedor,
                            item.MarcaProveedor,
                            esCargaManual: false);
                        await _catalogoQueryService.AgregarAsync(nuevoCatalogo, cancellationToken);
                        mapCatalogos[item.CodigoProveedor] = nuevoCatalogo;
                        nuevos.Add(new ItemNuevoImportadoDto
                        {
                            CodigoProveedor = nuevoCatalogo.CodigoProveedor,
                            Descripcion = nuevoCatalogo.DescripcionProveedor,
                            Costo = nuevoCatalogo.CostoReposicion
                        });
                    }

                    filasProcesadas++;
                }
                catch (Exception ex) when (ex is ArgumentException or DomainException)
                {
                    erroresDetalle.Add($"Fila {item.NumeroFila}: {ex.Message}");
                }
            }
        }
        catch
        {
            // Cancelación o falla inesperada a mitad del lote: las filas ya procesadas quedaron en el contexto de la
            // pantalla y se guardarían con la próxima operación exitosa.
            _unitOfWork.DescartarCambios();
            throw;
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        cronometro.Stop();

        return new ResultadoImportacionDto
        {
            TotalFilasProcesadas = filasProcesadas,
            NuevosRegistros = nuevos.Count,
            PreciosActualizados = cambiosDePrecio.Count,
            FilasConError = erroresDetalle.Count,
            ErroresDetalle = erroresDetalle,
            NuevosDetalle = nuevos,
            PreciosDetalle = cambiosDePrecio,
            TiempoTranscurrido = cronometro.Elapsed,
            ClasificaCatalogo = mapeo.ClasificarCatalogo
        };
    }

    private static CambioPrecioImportadoDto CrearCambioDePrecio(
        string codigoProveedor,
        Articulo articulo,
        decimal costoAnterior,
        decimal precioVentaAnterior)
    {
        return new CambioPrecioImportadoDto
        {
            CodigoProveedor = codigoProveedor,
            Descripcion = articulo.Descripcion,
            CostoAnterior = costoAnterior,
            CostoNuevo = articulo.CostoReposicion,
            PrecioVentaAnterior = precioVentaAnterior,
            PrecioVentaNuevo = articulo.PrecioVenta
        };
    }

    /// <summary>
    /// Normaliza (trim) y valida cada fila de la planilla contra los límites de columna y descarta duplicados
    /// de código (sin distinguir mayúsculas). Las filas descartadas se reportan en <paramref name="errores"/>
    /// para que un dato inválido no aborte el guardado de toda la importación. Los mensajes usan el número de
    /// fila real de la hoja, informado por el parser (H-02).
    /// </summary>
    private static List<ItemCatalogoImportadoDto> FiltrarFilasValidas(
        IReadOnlyList<ItemCatalogoImportadoDto> filas,
        List<string> errores)
    {
        var validas = new List<ItemCatalogoImportadoDto>(filas.Count);
        var codigosVistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var fila in filas)
        {
            string codigo = (fila.CodigoProveedor ?? string.Empty).Trim();
            string descripcion = (fila.Descripcion ?? string.Empty).Trim();
            string? codigoBarras = string.IsNullOrWhiteSpace(fila.CodigoBarras) ? null : fila.CodigoBarras.Trim();

            string? motivo = null;
            if (codigo.Length == 0)
            {
                motivo = "el código de proveedor está vacío.";
            }
            else if (codigo.Length > LongitudMaximaCodigo)
            {
                motivo = $"el código '{codigo}' supera los {LongitudMaximaCodigo} caracteres.";
            }
            else if (descripcion.Length == 0)
            {
                motivo = "la descripción está vacía.";
            }
            else if (descripcion.Length > LongitudMaximaDescripcion)
            {
                motivo = $"la descripción supera los {LongitudMaximaDescripcion} caracteres.";
            }
            else if (codigoBarras is { Length: > LongitudMaximaCodigo })
            {
                motivo = $"el código de barras supera los {LongitudMaximaCodigo} caracteres.";
            }
            else if (!codigosVistos.Add(codigo))
            {
                motivo = $"el código '{codigo}' está duplicado en la planilla (se conserva la primera aparición).";
            }

            if (motivo != null)
            {
                errores.Add($"Fila {fila.NumeroFila}: {motivo}");
                continue;
            }

            validas.Add(fila with { CodigoProveedor = codigo, Descripcion = descripcion, CodigoBarras = codigoBarras });
        }

        return validas;
    }

    public Task<IReadOnlyList<ValorDelProveedorDto>> ListarValoresDeClasificacionAsync(int idProveedor, CancellationToken cancellationToken = default)
    {
        return _catalogoQueryService.ObtenerValoresDeClasificacionAsync(idProveedor, cancellationToken);
    }

    public async Task<CatalogoProveedorDto> CrearItemCatalogoAsync(CrearItemCatalogoDto dto, CancellationToken cancellationToken = default)
    {
        await _crearItemCatalogoValidator.ValidateAndThrowAsync(dto, cancellationToken);

        var proveedor = await _proveedorRepository.GetByIdAsync(dto.IdProveedor, includeDeleted: false, cancellationToken);
        if (proveedor == null || proveedor.IsDeleted)
        {
            throw new DomainException($"No se encontró el proveedor con ID {dto.IdProveedor} o está dado de baja.");
        }

        // Misma forma que guarda CatalogoProveedor.Crear: solo recortado.
        string codigoNormalizado = dto.CodigoProveedor.Trim();
        string mensajeDuplicado = $"Ya existe un ítem con el código '{codigoNormalizado}' en el catálogo de {proveedor.RazonSocial}.";

        var existentes = await _catalogoQueryService.ObtenerMapaPorCodigosProveedorAsync(
            dto.IdProveedor,
            [codigoNormalizado],
            cancellationToken);
        if (existentes.Count > 0)
        {
            throw new DomainException(mensajeDuplicado);
        }

        var catalogo = CatalogoProveedor.Crear(
            dto.IdProveedor,
            dto.CodigoProveedor,
            dto.Descripcion,
            dto.CostoReposicion,
            dto.CodigoBarras,
            rubroProveedor: null,
            categoriaProveedor: null,
            dto.MarcaProveedor,
            esCargaManual: true);

        // El ítem nace clasificado con las reglas vigentes, en la misma unidad de trabajo que el alta (M-85).
        await ClasificarItemNuevoAsync(catalogo, cancellationToken);

        await _catalogoQueryService.AgregarAsync(catalogo, cancellationToken);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            // Otra terminal cargó el mismo código entre la comprobación y el guardado: el índice único es la garantía
            // final.
            throw new DomainException(mensajeDuplicado, ex);
        }

        return new CatalogoProveedorDto
        {
            Id = catalogo.Id,
            IdProveedor = catalogo.IdProveedor,
            ProveedorRazonSocial = proveedor.RazonSocial,
            CodigoProveedor = catalogo.CodigoProveedor,
            CodigoBarras = catalogo.CodigoBarras,
            DescripcionProveedor = catalogo.DescripcionProveedor,
            CostoReposicion = catalogo.CostoReposicion,
            FechaActualizacion = catalogo.FechaActualizacion,
            EsCargaManual = catalogo.EsCargaManual
        };
    }

    private async Task ClasificarItemNuevoAsync(CatalogoProveedor catalogo, CancellationToken cancellationToken)
    {
        var item = ItemAClasificar.Desde(catalogo);
        string[] terminos = item.Termino.Length > 0 ? [item.Termino] : [];
        string[] prefijos = item.PrefijoTitular is { } prefijo ? [prefijo] : [];

        var diccionarios = new DiccionariosDelLote(
            await _diccionarios.ObtenerParaLoteAsync(catalogo.IdProveedor, terminos, prefijos, cancellationToken));

        MotorDeClasificacion.RegistrarSugerencia(catalogo, item, diccionarios, []);
    }

    public async Task EliminarItemCatalogoAsync(int idCatalogoProveedor, CancellationToken cancellationToken = default)
    {
        // ObtenerPorIdAsync devuelve el ítem con seguimiento: el DeletedAt que fija DarDeBaja lo detecta EF Core al guardar.
        var catalogo = await _catalogoQueryService.ObtenerPorIdAsync(idCatalogoProveedor, cancellationToken);
        if (catalogo == null)
        {
            throw new DomainException($"No se encontró el ítem de catálogo con ID {idCatalogoProveedor}.");
        }

        catalogo.DarDeBaja();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<CatalogoPaginadoDto> ListarItemsCatalogoAsync(ConsultaCatalogoProveedorDto consulta, CancellationToken cancellationToken = default)
    {
        await _consultaCatalogoValidator.ValidateAndThrowAsync(consulta, cancellationToken);

        return await _catalogoQueryService.ObtenerCatalogoPaginadoAsync(consulta, cancellationToken);
    }

    public async Task<ResultadoIncorporacionDto> IncorporarArticulosATiendaAsync(IncorporarCatalogoArticulosDto dto, CancellationToken cancellationToken = default)
    {
        await _incorporarArticulosValidator.ValidateAndThrowAsync(dto, cancellationToken);

        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        // El validador garantiza que cada ítem del catálogo figura una sola vez.
        var itemPorCatalogo = dto.Items.ToDictionary(i => i.IdCatalogo);
        var ids = itemPorCatalogo.Keys.ToList();

        var catalogos = await _catalogoQueryService.ObtenerPorIdsAsync(ids, cancellationToken);

        // Los códigos se validan todos antes de modificar el catálogo: un código rechazado no deja ítems a medio vincular.
        var codigosPorCatalogo = catalogos
            .Where(c => !c.EstaVinculado)
            .ToDictionary(c => c.Id, c => CodigosDelArticuloNuevo(c, itemPorCatalogo[c.Id].CodigoBarrasNuevo));
        await ValidarCodigosDeBarrasLibresAsync(codigosPorCatalogo.Values.SelectMany(c => c), cancellationToken);

        int incorporados = 0;
        int omitidosYaVinculados = 0;

        foreach (var catalogo in catalogos)
        {
            // Un ítem que ya es fuente de un artículo, principal o adicional, no se duplica, pero se informa (H-11, J6).
            if (catalogo.EstaVinculado)
            {
                omitidosYaVinculados++;
                continue;
            }

            var item = itemPorCatalogo[catalogo.Id];
            var codigos = codigosPorCatalogo[catalogo.Id];

            var nuevoArticulo = new Articulo
            {
                Descripcion = catalogo.DescripcionProveedor,
                CodigoBarras = codigos.FirstOrDefault(),
                PorcentajeGanancia = item.PorcentajeGanancia,
                StockActual = item.StockInicial,
                StockMinimo = item.StockMinimo
            };
            nuevoArticulo.ReemplazarCodigosAdicionales(codigos.Skip(1));
            nuevoArticulo.CambiarAvisoStockBajo(item.AvisaStockBajo);

            // El origen lo deriva el servidor comparando lo confirmado con lo sugerido (M-34). Sin categoría, el
            // artículo queda sin clasificar; sin marca, solo si la persona no confirmó "Sin marca" (D-18).
            nuevoArticulo.Clasificar(
                item.IdCategoria,
                item.IdCategoria.HasValue
                    ? ReglasOrigenClasificacion.Derivar(item.IdCategoriaSugerida, item.IdCategoria)
                    : null,
                item.IdMarca,
                item.IdMarca.HasValue || item.SinMarcaConfirmada
                    ? ReglasOrigenClasificacion.Derivar(item.IdMarcaSugerida, item.IdMarca)
                    : null);

            // El ítem pasa a ser fuente y principal del artículo nuevo (A-16, J1), y la principal fija el costo y el
            // precio. El artículo aún no tiene id: EF Core completa la FK del ítem al guardar.
            catalogo.AsignarArticulo(nuevoArticulo);
            nuevoArticulo.MarcarFuentePrincipal(catalogo, redondeo);

            // Un precio fijado a mano manda sobre el calculado: se guarda tal cual y el markup se deriva de él. Va después
            // de MarcarFuentePrincipal porque necesita el costo de la fuente.
            if (item.PrecioVentaManual is decimal precioManual)
            {
                nuevoArticulo.FijarPrecioVenta(precioManual);
            }

            await _articuloRepository.AddAsync(nuevoArticulo, cancellationToken);
            incorporados++;
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            // Otra terminal ganó de mano entre la comprobación y el guardado: el índice único es la garantía final.
            throw new DomainException(
                "Otra terminal acaba de usar uno de los códigos de barras o de los ítems elegidos. Actualice el catálogo e intente de nuevo.",
                ex);
        }

        return new ResultadoIncorporacionDto
        {
            Incorporados = incorporados,
            OmitidosYaVinculados = omitidosYaVinculados
        };
    }

    /// <summary>
    /// Códigos con que nace el artículo, el principal primero: el que informa el proveedor (como viene, aunque esté mal
    /// armado) y el nuevo que cargó la persona, si es distinto (RF-04).
    /// </summary>
    private static List<string> CodigosDelArticuloNuevo(CatalogoProveedor catalogo, string? codigoNuevo)
    {
        return new[] { catalogo.CodigoBarras, codigoNuevo }
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim())
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Rechaza los códigos repetidos dentro del lote y los que ya usa un artículo activo, como principal o adicional.
    /// </summary>
    private async Task ValidarCodigosDeBarrasLibresAsync(IEnumerable<string> codigosDelLote, CancellationToken cancellationToken)
    {
        var codigos = codigosDelLote.ToList();
        if (codigos.Count == 0)
        {
            return;
        }

        if (codigos.GroupBy(c => c).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            throw new DomainException($"El código de barras '{repetido.Key}' está en más de un artículo de la incorporación.");
        }

        var existentes = await _articuloRepository.FindAsync(
            a => (a.CodigoBarras != null && codigos.Contains(a.CodigoBarras))
                || a.CodigosAdicionales.Any(c => codigos.Contains(c.Codigo)),
            includeDeleted: false,
            cancellationToken);
        if (existentes.Count > 0)
        {
            throw new DomainException(
                $"No se incorporó ningún artículo: uno de los códigos de barras ya lo tiene '{existentes[0].Descripcion}'.");
        }
    }

    public async Task VincularArticuloACatalogoAsync(
        int idArticulo,
        int idCatalogoProveedor,
        bool comoPrincipal,
        CancellationToken cancellationToken = default)
    {
        // Política global de redondeo del precio (D-38), leída una vez antes de modificar artículos.
        var redondeo = await _configuracionComercial.ObtenerRedondeoPrecioAsync(cancellationToken);

        var articulo = await _articuloRepository.GetByIdAsync(idArticulo, includeDeleted: false, cancellationToken);
        if (articulo == null)
        {
            throw new DomainException($"No se encontró el artículo con ID {idArticulo}.");
        }

        var catalogo = await _catalogoQueryService.ObtenerPorIdAsync(idCatalogoProveedor, cancellationToken);
        if (catalogo == null)
        {
            throw new DomainException($"No se encontró el ítem de catálogo con ID {idCatalogoProveedor}.");
        }

        // Un ítem es fuente de un solo artículo (A-1, H-17). El dominio lo vuelve a verificar; acá se adelanta solo
        // para nombrar en el mensaje al artículo que ya lo tiene.
        if (catalogo.EstaVinculado && !catalogo.EsFuenteDe(articulo))
        {
            var duenio = catalogo.IdArticulo.HasValue
                ? await _articuloRepository.GetByIdAsync(catalogo.IdArticulo.Value, includeDeleted: false, cancellationToken)
                : null;
            throw new DomainException(
                $"El ítem '{catalogo.CodigoProveedor}' ya está vinculado al artículo '{duenio?.Descripcion ?? "otro artículo"}'. " +
                "Desvincúlelo antes de vincularlo a otro artículo.");
        }

        catalogo.AsignarArticulo(articulo);

        // Una fuente adicional no toca el costo: solo lo fija la principal (A-2). Un artículo sin principal no tiene
        // quién le fije el costo, así que su primera fuente lo es sin preguntar (J4).
        if (!comoPrincipal && articulo.IdCatalogoProveedor.HasValue)
        {
            await GuardarVinculoAsync(catalogo, cancellationToken);
            return;
        }

        articulo.MarcarFuentePrincipal(catalogo, redondeo);

        await _articuloRepository.UpdateAsync(articulo, cancellationToken);

        // El costo del catálogo llega también a las presentaciones del artículo (RF-05, RF-21).
        var presentaciones = await _articuloRepository.FindAsync(
            a => a.IdArticuloOrigen == articulo.Id,
            includeDeleted: false,
            cancellationToken);
        foreach (var presentacion in presentaciones)
        {
            presentacion.RecalcularCostoDesdeOrigen(articulo.CostoReposicion, redondeo);
            await _articuloRepository.UpdateAsync(presentacion, cancellationToken);
        }

        await GuardarVinculoAsync(catalogo, cancellationToken);
    }

    /// <summary>
    /// Guarda el vínculo traduciendo el choque del índice único de fuente (RF-05): si otra terminal vinculó el mismo
    /// ítem a otro artículo entre la comprobación y el guardado, se informa igual que la comprobación previa.
    /// </summary>
    private async Task GuardarVinculoAsync(CatalogoProveedor catalogo, CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RestriccionDeUnicidadException ex)
        {
            throw new DomainException(
                $"El ítem '{catalogo.CodigoProveedor}' ya está vinculado a otro artículo. " +
                "Desvincúlelo antes de vincularlo a otro artículo.",
                ex);
        }
    }

    public async Task DesvincularFuenteAsync(int idCatalogoProveedor, CancellationToken cancellationToken = default)
    {
        var catalogo = await _catalogoQueryService.ObtenerPorIdAsync(idCatalogoProveedor, cancellationToken);
        if (catalogo == null)
        {
            throw new DomainException($"No se encontró el ítem de catálogo con ID {idCatalogoProveedor}.");
        }

        // Si era la principal, el artículo queda sin principal y conserva su último costo: no se elige otra sola,
        // porque cambiar la principal cambia el precio de venta (J5).
        if (catalogo.IdArticulo is int idArticulo)
        {
            var articulo = await _articuloRepository.GetByIdAsync(idArticulo, includeDeleted: false, cancellationToken);
            if (articulo?.IdCatalogoProveedor == catalogo.Id)
            {
                articulo.QuitarFuentePrincipal();
                await _articuloRepository.UpdateAsync(articulo, cancellationToken);
            }
        }

        catalogo.LiberarArticulo();
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

