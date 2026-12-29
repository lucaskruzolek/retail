using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.ExceptionServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Pedidos;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Articulos;

/// <summary>
/// ViewModel principal para la administración del catálogo de artículos y visualización de alertas de stock con push-down a SQL Server (RF-04, RF-08, Ley 8).
/// </summary>
public partial class ArticulosViewModel : ObservableObject, IDisposable
{
    private readonly IInventarioService _inventarioService;
    private readonly IArticuloDialogService _dialogService;
    private readonly IProveedorService? _proveedorService;
    private readonly ILogger<ArticulosViewModel> _logger;
    private readonly IClasificacionDialogService? _clasificacionDialogService;
    private readonly ICurrentUserSession? _session;
    private readonly FlujoPedirArticulos? _flujoPedir;
    private readonly IRubroService? _rubroService;

    // Falso hasta la primera carga, y de nuevo cuando el diálogo de clasificación cambió rubros, categorías o marcas.
    private bool _opcionesDeFiltroCargadas;

    private List<RubroDto> _cacheRubros = new();
    private List<CategoriaDto> _cacheCategorias = new();
    private List<MarcaDto> _cacheMarcas = new();
    private List<ProveedorDto> _cacheProveedores = new();

    private static readonly TimeSpan EsperaBusqueda = TimeSpan.FromMilliseconds(250);

    // Búsqueda, filtros y paginación comparten esta carga: nunca usan el DbContext de la pantalla al mismo
    // tiempo, solo la vigente actualiza la grilla y al salir de la pantalla se cancela (H-19).
    private readonly CargaSerializada _cargaArticulos;

    public ObservableCollection<ArticuloFila> Articulos { get; } = new();

    /// <summary>Filtro de la columna Categoría: las categorías agrupadas por rubro (filtrar un rubro es marcar el grupo).</summary>
    public FiltroColumnaViewModel FiltroCategoria { get; } = new("Categoría");

    public FiltroColumnaViewModel FiltroMarca { get; } = new("Marca");

    /// <summary>Filtro de la columna Distribuidor; incluye "Ninguno (o manual)".</summary>
    public FiltroColumnaViewModel FiltroDistribuidor { get; } = new("Distribuidor");

    /// <summary>Filtro de la columna Stock: estados disjuntos (sin stock, bajo, con stock).</summary>
    public FiltroColumnaViewModel FiltroEstadoStock { get; } = new("Stock");

    [ObservableProperty]
    private ArticuloDto? _articuloSeleccionado;

    /// <summary>Encabezado de la columna de selección: <c>null</c> cuando hay algunas filas marcadas y otras no.</summary>
    [ObservableProperty]
    private bool? _seleccionarTodos = false;

    [ObservableProperty]
    private bool _tieneArticulosSeleccionados;

    /// <summary>Filas marcadas en la página actual; la barra de acciones masivas la muestra.</summary>
    [ObservableProperty]
    private int _cantidadSeleccionados;

    private bool _actualizandoSeleccion;

    [ObservableProperty]
    private string _textoBusqueda = string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _mensajeEstado;

    [ObservableProperty]
    private string? _mensajeError;

    [ObservableProperty]
    private int _totalArticulos;

    [ObservableProperty]
    private int _totalAlertasStock;

    [ObservableProperty]
    private int _paginaActual = 1;

    [ObservableProperty]
    private int _tamanoPagina = 15;

    [ObservableProperty]
    private int _totalPaginas = 1;

    [ObservableProperty]
    private int _totalRegistrosFiltrados;

    /// <summary>La grilla muestra los artículos inactivos en lugar de los activos (RF-06).</summary>
    [ObservableProperty]
    private bool _verInactivos;

    public bool HayArticuloSeleccionado => ArticuloSeleccionado != null;

    public bool PuedeRetrocederPagina => PaginaActual > 1;

    public bool PuedeAvanzarPagina => PaginaActual < TotalPaginas;

    public IReadOnlyList<int> TamanosPaginaDisponibles { get; } = OpcionesPaginacion.Tamanos;

    public bool HayFiltrosActivos =>
        !string.IsNullOrWhiteSpace(TextoBusqueda) ||
        FiltrosDeColumna.Any(f => f.HayFiltroActivo);

    private IEnumerable<FiltroColumnaViewModel> FiltrosDeColumna => [FiltroCategoria, FiltroMarca, FiltroDistribuidor, FiltroEstadoStock];

    /// <summary>
    /// Solo el Gerente y el Encargado administran rubros, categorías y marcas (D-5, RF-04).
    /// </summary>
    public bool PuedeAdministrarClasificacion =>
        _clasificacionDialogService is not null &&
        _session is not null &&
        (_session.EsGerente || _session.EsEncargado);

    /// <summary>Solo el Gerente y el Encargado ven las acciones de pedir (A-14).</summary>
    public bool PuedePedir => _flujoPedir?.PuedePedir == true;

    private readonly IConfiguracionComercialService? _configuracionComercial;

    /// <summary>
    /// Política global de redondeo (D-38) para la vista previa de precio de los formularios. Se lee en cada apertura y no
    /// se cachea: el Gerente pudo cambiarla desde otra terminal.
    /// </summary>
    private async Task<RedondeoPrecioEnum> ObtenerRedondeoPrecioAsync()
    {
        return _configuracionComercial is null
            ? RedondeoPrecioEnum.EnteroMasCercano
            : await _configuracionComercial.ObtenerRedondeoPrecioAsync();
    }

    /// <summary>
    /// Markup predeterminado que el Gerente configuró en Ajustes, para precargar el alta. Se lee en cada apertura, igual
    /// que el redondeo.
    /// </summary>
    private async Task<decimal> ObtenerPorcentajeGananciaPredeterminadoAsync()
    {
        return _configuracionComercial is null
            ? ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica
            : await _configuracionComercial.ObtenerPorcentajeGananciaPredeterminadoAsync();
    }

    public ArticulosViewModel(
        IInventarioService inventarioService,
        IArticuloDialogService dialogService,
        IProveedorService? proveedorService = null,
        ILogger<ArticulosViewModel>? logger = null,
        IClasificacionDialogService? clasificacionDialogService = null,
        ICurrentUserSession? session = null,
        FlujoPedirArticulos? flujoPedir = null,
        IRubroService? rubroService = null,
        IConfiguracionComercialService? configuracionComercial = null)
    {
        _configuracionComercial = configuracionComercial;
        _inventarioService = inventarioService ?? throw new ArgumentNullException(nameof(inventarioService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _proveedorService = proveedorService;
        _logger = logger ?? NullLogger<ArticulosViewModel>.Instance;
        _cargaArticulos = new CargaSerializada(_logger);
        _clasificacionDialogService = clasificacionDialogService;
        _session = session;
        _flujoPedir = flujoPedir;
        _rubroService = rubroService;

        // Los estados de stock son fijos; las demás opciones llegan con la primera carga.
        FiltroEstadoStock.CargarOpciones(
        [
            new OpcionFiltroColumna((int)FiltroStockArticuloEnum.SinStock, "Sin stock"),
            new OpcionFiltroColumna((int)FiltroStockArticuloEnum.StockBajo, "Stock bajo"),
            new OpcionFiltroColumna((int)FiltroStockArticuloEnum.ConStock, "Con stock"),
            new OpcionFiltroColumna((int)FiltroStockArticuloEnum.SinAviso, "Sin aviso")
        ]);

        foreach (var filtro in FiltrosDeColumna)
        {
            filtro.Aplicado += AlAplicarFiltroDeColumna;
        }
    }

    private void AlAplicarFiltroDeColumna(object? sender, EventArgs e)
    {
        PaginaActual = 1;
        ActualizarEstadoFiltros();
        _ = CargarArticulosAsync();
    }

    [RelayCommand(CanExecute = nameof(HayFiltrosActivos))]
    public void LimpiarFiltros()
    {
        TextoBusqueda = string.Empty;
        foreach (var filtro in FiltrosDeColumna)
        {
            filtro.QuitarFiltro();
        }

        ActualizarEstadoFiltros();
        PaginaActual = 1;
        _ = CargarArticulosAsync();
    }

    partial void OnArticuloSeleccionadoChanged(ArticuloDto? value)
    {
        OnPropertyChanged(nameof(HayArticuloSeleccionado));
    }

    partial void OnIsBusyChanged(bool value)
    {
        AdministrarClasificacionCommand.NotifyCanExecuteChanged();
    }

    private bool PuedeAbrirAdministracion => PuedeAdministrarClasificacion && !IsBusy;

    /// <summary>
    /// Abre el diálogo de administración de rubros, categorías y marcas. Si hubo cambios, recarga las opciones de los
    /// filtros de columna, que solo se cargan una vez (Track 6.5).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeAbrirAdministracion))]
    private async Task AdministrarClasificacionAsync()
    {
        if (!PuedeAdministrarClasificacion)
        {
            return;
        }

        if (_clasificacionDialogService!.AbrirAdministracion())
        {
            await RecargarClasificacionAsync();
        }
    }

    /// <summary>
    /// Vacía las cachés de rubros, categorías y marcas para que la carga habitual las vuelva a pedir. Cada filtro de
    /// columna conserva lo aplicado que siga existiendo (<see cref="FiltroColumnaViewModel.CargarOpciones"/>).
    /// </summary>
    private Task RecargarClasificacionAsync()
    {
        _cacheRubros = new List<RubroDto>();
        _cacheCategorias = new List<CategoriaDto>();
        _cacheMarcas = new List<MarcaDto>();
        _opcionesDeFiltroCargadas = false;

        return CargarArticulosAsync();
    }

    partial void OnTextoBusquedaChanged(string value)
    {
        PaginaActual = 1;
        ActualizarEstadoFiltros();
        _ = CargarArticulosConEsperaAsync(EsperaBusqueda);
    }

    private void ActualizarEstadoFiltros()
    {
        OnPropertyChanged(nameof(HayFiltrosActivos));
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
    }

    partial void OnVerInactivosChanged(bool value)
    {
        PaginaActual = 1;
        _ = CargarArticulosAsync();
    }

    partial void OnTamanoPaginaChanged(int value)
    {
        PaginaActual = 1;
        _ = CargarArticulosAsync();
    }

    [RelayCommand]
    public Task CargarArticulosAsync(CancellationToken cancellationToken = default)
    {
        return CargarArticulosConEsperaAsync(TimeSpan.Zero, cancellationToken);
    }

    private async Task CargarArticulosConEsperaAsync(TimeSpan espera, CancellationToken cancellationToken = default)
    {
        bool cargarFiltros = !_opcionesDeFiltroCargadas;
        var consulta = new ConsultaArticulosDto
        {
            TerminoBusqueda = TextoBusqueda,
            IdsCategoria = FiltroCategoria.IdsAplicados,
            IdsMarca = FiltroMarca.IdsAplicados,
            IdsProveedor = FiltroDistribuidor.IdsAplicados,
            EstadosStock = FiltroEstadoStock.IdsAplicados.Select(id => (FiltroStockArticuloEnum)id).ToList(),
            SoloInactivos = VerInactivos,
            Pagina = PaginaActual,
            TamanoPagina = TamanoPagina
        };

        IsBusy = true;
        MensajeError = null;
        MensajeEstado = "Cargando catálogo de artículos...";

        await _cargaArticulos.EjecutarAsync(
            async token =>
            {
                // Las consultas de una misma carga son secuenciales: nunca se solapan sobre el DbContext.
                IReadOnlyList<RubroDto>? rubros = null;
                IReadOnlyList<CategoriaDto>? categorias = null;
                IReadOnlyList<MarcaDto>? marcas = null;
                IReadOnlyList<ProveedorDto>? proveedores = null;

                if (cargarFiltros)
                {
                    if (_rubroService != null)
                    {
                        rubros = await _rubroService.ListarAsync(null, token);
                    }

                    categorias = await _inventarioService.ListarCategoriasAsync(token);
                    marcas = await _inventarioService.ListarMarcasAsync(token);
                    if (_proveedorService != null)
                    {
                        proveedores = await _proveedorService.ListarProveedoresAsync(token);
                    }
                }

                var pagina = await Task.Run(() => _inventarioService.ListarArticulosPaginadosAsync(consulta, token), token);
                return (Rubros: rubros, Categorias: categorias, Marcas: marcas, Proveedores: proveedores, Pagina: pagina);
            },
            resultado => MostrarArticulos(resultado.Rubros, resultado.Categorias, resultado.Marcas, resultado.Proveedores, resultado.Pagina),
            ex =>
            {
                _logger.LogError(ex, "Error al cargar el catálogo de artículos: {Mensaje}", ex.Message);
                MensajeError = $"Error al cargar catálogo: {ex.Message}";
                _dialogService.MostrarError("Error de Carga", ex.Message);
            },
            espera,
            cancellationToken);

        IsBusy = _cargaArticulos.EnCurso;
    }

    private void MostrarArticulos(
        IReadOnlyList<RubroDto>? rubros,
        IReadOnlyList<CategoriaDto>? categorias,
        IReadOnlyList<MarcaDto>? marcas,
        IReadOnlyList<ProveedorDto>? proveedores,
        ArticulosPaginadosDto resultado)
    {
        if (categorias is not null && marcas is not null)
        {
            _cacheCategorias = categorias.ToList();
            _cacheMarcas = marcas.ToList();
            if (rubros is not null)
            {
                _cacheRubros = rubros.ToList();
            }
            if (proveedores is not null)
            {
                _cacheProveedores = proveedores.ToList();
            }

            EjecutarEnDispatcher(CargarOpcionesDeFiltro);
            _opcionesDeFiltroCargadas = true;
        }

        EjecutarEnDispatcher(() =>
        {
            LimpiarFilas();
            foreach (var art in resultado.Items)
            {
                var fila = new ArticuloFila(art);
                fila.PropertyChanged += Fila_PropertyChanged;
                Articulos.Add(fila);
            }

            ActualizarEstadoSeleccion();
        });

        TotalArticulos = resultado.TotalArticulos;
        TotalAlertasStock = resultado.TotalAlertasStock;
        TotalRegistrosFiltrados = resultado.TotalRegistros;
        TotalPaginas = resultado.TotalPaginas;

        OnPropertyChanged(nameof(PuedeRetrocederPagina));
        OnPropertyChanged(nameof(PuedeAvanzarPagina));
    }

    /// <summary>
    /// Opciones de los filtros de columna a partir de lo que la pantalla ya cargó. Las categorías se agrupan por rubro
    /// (orden alfabético de rubro y de categoría); sin servicio de rubros se muestran sin grupos.
    /// </summary>
    private void CargarOpcionesDeFiltro()
    {
        var nombresRubro = _cacheRubros.ToDictionary(r => r.IdRubro, r => r.NombreRubro);
        var categorias = _cacheCategorias
            .Select(c => new OpcionFiltroColumna(
                c.IdCategoria,
                c.NombreCategoria,
                nombresRubro.Count == 0 ? null : nombresRubro.GetValueOrDefault(c.IdRubro, "Sin rubro")))
            .OrderBy(o => o.Grupo, StringComparer.CurrentCulture)
            .ThenBy(o => o.Nombre, StringComparer.CurrentCulture);
        FiltroCategoria.CargarOpciones(categorias);

        FiltroMarca.CargarOpciones(_cacheMarcas.Select(m => new OpcionFiltroColumna(m.IdMarca, m.NombreMarca)));

        FiltroDistribuidor.CargarOpciones(
        [
            new OpcionFiltroColumna(ConsultaArticulosDto.IdProveedorManual, "Ninguno (o manual)"),
            .. _cacheProveedores.Select(p => new OpcionFiltroColumna(p.IdProveedor, p.RazonSocial))
        ]);

        ActualizarEstadoFiltros();
    }

    /// <summary>
    /// Ejecuta un acceso a datos de una acción (abrir un formulario, dar de baja) cuando termina la carga en curso: usan el
    /// mismo DbContext y EF Core no admite dos operaciones simultáneas (H-19). No debe abrir diálogos ni recargar la grilla.
    /// </summary>
    /// <returns><c>false</c> si se salió de la pantalla antes de terminar: la acción se abandona sin avisos.</returns>
    private async Task<bool> EnTurnoAsync(Func<Task> acceso)
    {
        bool completado = false;
        Exception? error = null;

        await _cargaArticulos.EjecutarOperacionAsync(
            async _ =>
            {
                await acceso();
                return true;
            },
            resultado => completado = resultado,
            ex => error = ex);

        if (error is not null)
        {
            ExceptionDispatchInfo.Throw(error);
        }

        return completado;
    }

    private async Task AsegurarCategoriasYMarcasAsync()
    {
        if (_cacheCategorias.Count == 0 || _cacheMarcas.Count == 0)
        {
            _cacheCategorias = (await _inventarioService.ListarCategoriasAsync()).ToList();
            _cacheMarcas = (await _inventarioService.ListarMarcasAsync()).ToList();
        }
    }

    [RelayCommand]
    public async Task NuevoArticuloAsync()
    {
        try
        {
            RedondeoPrecioEnum redondeoPrecio = default;
            decimal porcentajeGanancia = 0m;
            if (!await EnTurnoAsync(async () =>
            {
                await AsegurarCategoriasYMarcasAsync();
                redondeoPrecio = await ObtenerRedondeoPrecioAsync();
                porcentajeGanancia = await ObtenerPorcentajeGananciaPredeterminadoAsync();
            }))
            {
                return;
            }

            var nuevoDto = _dialogService.MostrarDialogoCrear(
                _cacheCategorias,
                _cacheMarcas,
                async (crearDto) =>
                {
                    await _inventarioService.CrearArticuloAsync(crearDto);
                },
                redondeoPrecio,
                porcentajeGanancia);

            if (nuevoDto != null)
            {
                _dialogService.MostrarAviso("El artículo fue incorporado al catálogo exitosamente.", TipoAvisoFlotanteEnum.Exito);
                await CargarArticulosAsync();
            }
        }
        catch (DomainException dex)
        {
            _logger.LogWarning(dex, "Validación de negocio al crear artículo: {Mensaje}", dex.Message);
            _dialogService.MostrarError("Regla de Catálogo", dex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado al crear artículo: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Error Inesperado", ex.Message);
        }
    }

    [RelayCommand]
    public async Task EditarArticuloAsync(ArticuloDto? param)
    {
        var target = param ?? ArticuloSeleccionado;
        if (target == null)
        {
            _dialogService.MostrarAviso("Seleccione un artículo de la grilla para modificar.", TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        try
        {
            IReadOnlyList<FuenteArticuloDto> fuentes = [];
            RedondeoPrecioEnum redondeoPrecio = default;
            if (!await EnTurnoAsync(async () =>
            {
                await AsegurarCategoriasYMarcasAsync();

                // Se leen al abrir y no se cachean: otra pantalla pudo cambiar las fuentes (A-19). Una presentación
                // derivada no tiene fuentes propias (RF-21).
                if (!target.EsDerivado)
                {
                    fuentes = await _inventarioService.ObtenerFuentesDeArticuloAsync(target.IdArticulo);
                }

                redondeoPrecio = await ObtenerRedondeoPrecioAsync();
            }))
            {
                return;
            }

            var modificadoDto = _dialogService.MostrarDialogoModificar(
                target,
                fuentes,
                _cacheCategorias,
                _cacheMarcas,
                async (actDto) =>
                {
                    await _inventarioService.ActualizarArticuloAsync(actDto);
                },
                redondeoPrecio);

            if (modificadoDto != null)
            {
                _dialogService.MostrarAviso("El artículo fue actualizado exitosamente.", TipoAvisoFlotanteEnum.Exito);
                await CargarArticulosAsync();
            }
        }
        catch (DomainException dex)
        {
            _logger.LogWarning(dex, "Validación de negocio al modificar artículo: {Mensaje}", dex.Message);
            _dialogService.MostrarError("Regla de Catálogo", dex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado al modificar artículo: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Error Inesperado", ex.Message);
        }
    }

    [RelayCommand]
    public async Task BajaArticuloAsync(ArticuloDto? param)
    {
        var target = param ?? ArticuloSeleccionado;
        if (target == null)
        {
            _dialogService.MostrarAviso(
                "Seleccione un artículo de la grilla para dar de baja.",
                TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        var confirmacion = _dialogService.Confirmar(
            "Confirmar Baja de Artículo",
            $"¿Está seguro de dar de baja el artículo '{target.Descripcion}'?\nEl registro será archivado lógicamente (Soft Delete).");

        if (!confirmacion)
        {
            return;
        }

        try
        {
            IsBusy = true;
            if (!await EnTurnoAsync(() => _inventarioService.BajaArticuloAsync(target.IdArticulo)))
            {
                return;
            }

            _dialogService.MostrarAviso(
                $"El artículo '{target.Descripcion}' fue dado de baja correctamente.",
                TipoAvisoFlotanteEnum.Exito);
            await CargarArticulosAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al dar de baja el artículo {Id}: {Mensaje}", target.IdArticulo, ex.Message);
            _dialogService.MostrarError("Error de Baja", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Alta de una presentación derivada del artículo indicado, por ejemplo la unidad suelta de un pack (RF-21).
    /// </summary>
    [RelayCommand]
    public async Task CrearPresentacionAsync(ArticuloDto? param)
    {
        var origen = param ?? ArticuloSeleccionado;
        if (origen == null)
        {
            _dialogService.MostrarAviso(
                "Seleccione el artículo de compra (por ejemplo, el pack) para crear su presentación.",
                TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        // Aviso temprano con las mismas reglas que valida el Dominio (un solo nivel, sin servicios).
        if (origen.EsDerivado)
        {
            _dialogService.MostrarAviso(
                $"'{origen.Descripcion}' ya es una presentación derivada: no puede ser origen de otra.",
                TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        if (origen.EsServicio)
        {
            _dialogService.MostrarAviso(
                "Un servicio no maneja stock y no puede tener presentaciones.",
                TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        try
        {
            RedondeoPrecioEnum redondeoPrecio = default;
            if (!await EnTurnoAsync(async () => redondeoPrecio = await ObtenerRedondeoPrecioAsync()))
            {
                return;
            }

            var creada = _dialogService.MostrarDialogoCrearPresentacion(
                origen,
                async (dto) =>
                {
                    await _inventarioService.CrearPresentacionAsync(dto);
                },
                redondeoPrecio);

            if (creada != null)
            {
                _dialogService.MostrarAviso(
                    $"Se creó la presentación '{creada.Descripcion}'. Para darle stock, fraccione el artículo de origen.",
                    TipoAvisoFlotanteEnum.Exito, TimeSpan.FromSeconds(8));
                await CargarArticulosAsync();
            }
        }
        catch (DomainException dex)
        {
            _logger.LogWarning(dex, "Validación de negocio al crear presentación: {Mensaje}", dex.Message);
            _dialogService.MostrarError("Regla de Catálogo", dex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado al crear presentación: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Error Inesperado", ex.Message);
        }
    }

    /// <summary>
    /// Abre unidades del artículo de origen y las suma a la presentación indicada (RF-21).
    /// </summary>
    [RelayCommand]
    public async Task FraccionarAsync(ArticuloDto? param)
    {
        var derivado = param ?? ArticuloSeleccionado;
        if (derivado == null)
        {
            _dialogService.MostrarAviso(
                "Seleccione la presentación (por ejemplo, la unidad suelta) que quiere reponer.",
                TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        if (derivado.IdArticuloOrigen is not int idArticuloOrigen)
        {
            _dialogService.MostrarAviso(
                $"'{derivado.Descripcion}' no es una presentación derivada: no tiene un artículo de origen para fraccionar.",
                TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        try
        {
            // El diálogo necesita el stock vigente del origen para la vista previa y el aviso temprano.
            ArticuloDto? origen = null;
            if (!await EnTurnoAsync(async () => origen = await _inventarioService.ObtenerPorIdAsync(idArticuloOrigen)))
            {
                return;
            }

            if (origen == null)
            {
                _dialogService.MostrarError("Fraccionamiento", $"El artículo de origen de '{derivado.Descripcion}' fue dado de baja.");
                return;
            }

            var unidades = _dialogService.MostrarDialogoFraccionar(
                derivado,
                origen,
                (dto) => _inventarioService.FraccionarAsync(dto));

            if (unidades != null)
            {
                _dialogService.MostrarAviso(
                    $"Se sumaron {unidades} unidad(es) a '{derivado.Descripcion}'.",
                    TipoAvisoFlotanteEnum.Exito);
                await CargarArticulosAsync();
            }
        }
        catch (DomainException dex)
        {
            _logger.LogWarning(dex, "Validación de negocio al fraccionar: {Mensaje}", dex.Message);
            _dialogService.MostrarError("Regla de Stock", dex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado al fraccionar: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Error Inesperado", ex.Message);
        }
    }

    /// <summary>Activa o desactiva el aviso de stock bajo de una fila: lo contrario de como está (RF-08).</summary>
    [RelayCommand]
    private Task AlternarAvisoStockAsync(ArticuloDto? articulo)
    {
        return articulo is null || articulo.EsServicio
            ? Task.CompletedTask
            : CambiarAvisoStockAsync([articulo.IdArticulo], !articulo.AvisaStockBajo);
    }

    [RelayCommand]
    private Task ActivarAvisoStockSeleccionadosAsync()
    {
        return CambiarAvisoStockAsync(IdsSeleccionadosConStock(), avisar: true);
    }

    [RelayCommand]
    private Task SilenciarAvisoStockSeleccionadosAsync()
    {
        return CambiarAvisoStockAsync(IdsSeleccionadosConStock(), avisar: false);
    }

    /// <summary>Los servicios no llevan stock: se ignoran aunque estén marcados.</summary>
    private List<int> IdsSeleccionadosConStock()
    {
        return Articulos
            .Where(f => f.EstaSeleccionado && !f.Articulo.EsServicio)
            .Select(f => f.Articulo.IdArticulo)
            .ToList();
    }

    /// <summary>Marca una fila como inactiva o la reactiva: lo contrario de como está (RF-06).</summary>
    [RelayCommand]
    private Task AlternarActivoAsync(ArticuloDto? articulo)
    {
        return articulo is null ? Task.CompletedTask : CambiarEstadoActivoAsync([articulo.IdArticulo], !articulo.EstaActivo);
    }

    /// <summary>Los seleccionados son todos activos o todos inactivos, según <see cref="VerInactivos"/>.</summary>
    [RelayCommand]
    private Task AlternarActivoSeleccionadosAsync()
    {
        var ids = Articulos.Where(f => f.EstaSeleccionado).Select(f => f.Articulo.IdArticulo).ToList();

        return ids.Count == 0 ? Task.CompletedTask : CambiarEstadoActivoAsync(ids, activo: VerInactivos);
    }

    private async Task CambiarEstadoActivoAsync(List<int> idsArticulos, bool activo)
    {
        try
        {
            if (!await EnTurnoAsync(() => _inventarioService.CambiarEstadoActivoAsync(idsArticulos, activo)))
            {
                return;
            }

            _dialogService.MostrarAviso(
                activo
                    ? $"Artículos reactivados: {idsArticulos.Count}."
                    : $"Artículos marcados como inactivos: {idsArticulos.Count}. Para verlos, active \"Ver inactivos\".",
                TipoAvisoFlotanteEnum.Exito);
            await CargarArticulosAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cambiar el estado activo: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Estado del artículo", ex.Message);
        }
    }

    private async Task CambiarAvisoStockAsync(List<int> idsArticulos, bool avisar)
    {
        if (idsArticulos.Count == 0)
        {
            _dialogService.MostrarAviso("Los servicios no llevan stock: no hay avisos que cambiar.", TipoAvisoFlotanteEnum.Advertencia);
            return;
        }

        try
        {
            if (!await EnTurnoAsync(() => _inventarioService.CambiarAvisoStockBajoAsync(idsArticulos, avisar)))
            {
                return;
            }

            var cantidad = idsArticulos.Count == 1 ? "1 artículo" : $"{idsArticulos.Count} artículos";
            _dialogService.MostrarAviso(
                avisar
                    ? $"Se activó el aviso de stock bajo en {cantidad}."
                    : $"Se desactivó el aviso de stock bajo en {cantidad}.",
                TipoAvisoFlotanteEnum.Exito);
            await CargarArticulosAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cambiar el aviso de stock bajo: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Aviso de stock bajo", ex.Message);
        }
    }

    // ------------------------------------------------------------------ //
    // Baja y cambio de rubro o categoría en lote (RF-04, RF-06)          //
    // ------------------------------------------------------------------ //

    private List<ArticuloDto> ArticulosMarcados()
    {
        return Articulos.Where(f => f.EstaSeleccionado).Select(f => f.Articulo).ToList();
    }

    [RelayCommand]
    private async Task EliminarSeleccionadosAsync()
    {
        var seleccionados = ArticulosMarcados();
        if (seleccionados.Count == 0)
        {
            return;
        }

        var cantidad = DescribirCantidad(seleccionados.Count);
        if (!_dialogService.Confirmar(
            "Confirmar Baja de Artículos",
            $"¿Está seguro de dar de baja {cantidad}?\nLos registros serán archivados lógicamente (Soft Delete)."))
        {
            return;
        }

        try
        {
            IsBusy = true;
            if (!await EnTurnoAsync(() => _inventarioService.BajaArticulosAsync(seleccionados.Select(a => a.IdArticulo).ToList())))
            {
                return;
            }

            _dialogService.MostrarAviso($"Se dio de baja {cantidad}.", TipoAvisoFlotanteEnum.Exito);
            await CargarArticulosAsync();

            // Si se dio de baja toda la última página, se muestra la que quedó última.
            if (Articulos.Count == 0 && PaginaActual > 1)
            {
                PaginaActual = Math.Max(1, TotalPaginas);
                await CargarArticulosAsync();
            }
        }
        catch (DomainException dex)
        {
            _logger.LogWarning(dex, "Validación de negocio al dar de baja artículos: {Mensaje}", dex.Message);
            _dialogService.MostrarError("Error de Baja", dex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al dar de baja artículos: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Error de Baja", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>El artículo no tiene rubro propio: se elige el rubro y, dentro de él, la categoría (RF-04).</summary>
    [RelayCommand]
    private Task CambiarRubroSeleccionadosAsync()
    {
        return CambiarClasificacionSeleccionadosAsync("Cambiar rubro", proponerRubroActual: false);
    }

    [RelayCommand]
    private Task CambiarCategoriaSeleccionadosAsync()
    {
        return CambiarClasificacionSeleccionadosAsync("Cambiar categoría", proponerRubroActual: true);
    }

    private async Task CambiarClasificacionSeleccionadosAsync(string titulo, bool proponerRubroActual)
    {
        var seleccionados = ArticulosMarcados();
        if (seleccionados.Count == 0 || _rubroService is null)
        {
            return;
        }

        try
        {
            // Se leen al abrir: otra terminal pudo cambiar la clasificación.
            IReadOnlyList<RubroDto> rubros = [];
            IReadOnlyList<CategoriaDto> categorias = [];
            if (!await EnTurnoAsync(async () =>
            {
                rubros = await _rubroService.ListarAsync(null);
                categorias = await _inventarioService.ListarCategoriasAsync();
            }))
            {
                return;
            }

            var rubrosActuales = seleccionados
                .Select(a => categorias.FirstOrDefault(c => c.IdCategoria == a.IdCategoria)?.IdRubro)
                .Distinct()
                .ToList();
            var idRubroInicial = proponerRubroActual && rubrosActuales.Count == 1 ? rubrosActuales[0] : null;

            var cantidad = DescribirCantidad(seleccionados.Count);
            var idCategoria = _dialogService.MostrarDialogoCambiarCategoria(titulo, cantidad, rubros, categorias, idRubroInicial);
            if (idCategoria is not int id)
            {
                return;
            }

            if (!await EnTurnoAsync(() => _inventarioService.CambiarCategoriaAsync(seleccionados.Select(a => a.IdArticulo).ToList(), id)))
            {
                return;
            }

            var nombre = categorias.FirstOrDefault(c => c.IdCategoria == id)?.NombreCategoria;
            _dialogService.MostrarAviso($"Categoría \"{nombre}\" asignada a {cantidad}.", TipoAvisoFlotanteEnum.Exito);
            await CargarArticulosAsync();
        }
        catch (DomainException dex)
        {
            _logger.LogWarning(dex, "Validación de negocio al cambiar la categoría: {Mensaje}", dex.Message);
            _dialogService.MostrarError(titulo, dex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cambiar la categoría: {Mensaje}", ex.Message);
            _dialogService.MostrarError(titulo, ex.Message);
        }
    }

    private static string DescribirCantidad(int cantidad)
    {
        return cantidad == 1 ? "1 artículo" : $"{cantidad} artículos";
    }

    // ------------------------------------------------------------------ //
    // Selección y pedido al proveedor (Track 4.3, A-17)                  //
    // ------------------------------------------------------------------ //

    /// <summary>"Pedir" de una fila: es un lote de uno (G4).</summary>
    [RelayCommand]
    private Task PedirArticuloAsync(ArticuloFila? fila)
    {
        return fila is null ? Task.CompletedTask : PedirAsync([fila]);
    }

    [RelayCommand]
    private Task PedirSeleccionadosAsync()
    {
        var seleccionadas = Articulos.Where(f => f.EstaSeleccionado).ToList();
        return seleccionadas.Count == 0 ? Task.CompletedTask : PedirAsync(seleccionadas);
    }

    /// <summary>
    /// Pide los artículos que tienen alguna fuente, a la principal o, sin ella, a la más barata (paso 3c); los demás se
    /// informan en el modal con su motivo. Aquí no se ofrece incorporar: un artículo ya está en la tienda, lo que le
    /// falta es la fuente (A-17).
    /// </summary>
    private async Task PedirAsync(IReadOnlyList<ArticuloFila> filas)
    {
        if (_flujoPedir is null || !PuedePedir)
        {
            return;
        }

        var idsCatalogo = filas
            .Where(f => f.SePuedePedir)
            .Select(f => f.IdFuenteParaPedir!.Value)
            .Distinct()
            .ToList();
        var avisosPrevios = filas
            .Where(f => !f.SePuedePedir)
            .Select(f => $"{f.Articulo.Descripcion}: {f.MotivoNoSePuedePedir}")
            .ToList();

        // Filtrar por un distribuidor es elegir a quién reponer: el modal arranca en su fuente (Track 4.3, K6). Con
        // varios distribuidores elegidos no hay uno preferido.
        var distribuidoresElegidos = FiltroDistribuidor.IdsAplicados.Where(id => id > 0).ToList();
        var resultado = await _flujoPedir.PedirAsync(
            idsCatalogo,
            avisosPrevios,
            ofrecerIncorporar: false,
            _cargaArticulos,
            idProveedorPreferido: distribuidoresElegidos.Count == 1 ? distribuidoresElegidos[0] : null);

        if (resultado.MensajeError is not null)
        {
            _dialogService.MostrarError("No se pudo pedir", resultado.MensajeError);
            return;
        }

        if (resultado.Accion == AccionPedirArticulosEnum.Confirmar)
        {
            foreach (var fila in Articulos)
            {
                fila.EstaSeleccionado = false;
            }

            _dialogService.MostrarInformacion("Pedido a proveedor", resultado.MensajeEstado!);
        }
    }

    /// <summary>Quita la marca de todas las filas de la página ("Cancelar selección" de la barra de acciones masivas).</summary>
    [RelayCommand]
    private void LimpiarSeleccion()
    {
        SeleccionarTodos = false;
    }

    partial void OnSeleccionarTodosChanged(bool? value)
    {
        if (_actualizandoSeleccion || value is null)
        {
            return;
        }

        _actualizandoSeleccion = true;
        try
        {
            foreach (var fila in Articulos)
            {
                fila.EstaSeleccionado = value.Value;
            }
        }
        finally
        {
            _actualizandoSeleccion = false;
        }

        ActualizarEstadoSeleccion();
    }

    private void Fila_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ArticuloFila.EstaSeleccionado) && !_actualizandoSeleccion)
        {
            ActualizarEstadoSeleccion();
        }
    }

    /// <summary>Recalcula el encabezado (todas, ninguna o algunas) y si hay algo para pedir.</summary>
    private void ActualizarEstadoSeleccion()
    {
        int seleccionadas = Articulos.Count(f => f.EstaSeleccionado);
        TieneArticulosSeleccionados = seleccionadas > 0;
        CantidadSeleccionados = seleccionadas;

        _actualizandoSeleccion = true;
        try
        {
            SeleccionarTodos = seleccionadas == 0 ? false : seleccionadas == Articulos.Count ? true : null;
        }
        finally
        {
            _actualizandoSeleccion = false;
        }
    }

    private void LimpiarFilas()
    {
        foreach (var fila in Articulos)
        {
            fila.PropertyChanged -= Fila_PropertyChanged;
        }

        Articulos.Clear();
    }

    [RelayCommand]
    public async Task PaginaSiguienteAsync()
    {
        if (PuedeAvanzarPagina)
        {
            PaginaActual++;
            await CargarArticulosAsync();
        }
    }

    [RelayCommand]
    public async Task PaginaAnteriorAsync()
    {
        if (PuedeRetrocederPagina)
        {
            PaginaActual--;
            await CargarArticulosAsync();
        }
    }

    [RelayCommand]
    public async Task PrimeraPaginaAsync()
    {
        if (PaginaActual != 1)
        {
            PaginaActual = 1;
            await CargarArticulosAsync();
        }
    }

    [RelayCommand]
    public async Task UltimaPaginaAsync()
    {
        if (PaginaActual != TotalPaginas)
        {
            PaginaActual = TotalPaginas;
            await CargarArticulosAsync();
        }
    }

    /// <summary>Va a una página puntual (los números de la barra de paginación); fuera de rango no hace nada.</summary>
    [RelayCommand]
    public async Task IrAPaginaAsync(int pagina)
    {
        if (pagina >= 1 && pagina <= TotalPaginas && pagina != PaginaActual)
        {
            PaginaActual = pagina;
            await CargarArticulosAsync();
        }
    }

    private static void EjecutarEnDispatcher(Action action)
    {
        if (System.Windows.Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(action);
        }
        else
        {
            action();
        }
    }

    /// <summary>
    /// Lo invoca el scope de la pantalla al salir de ella: cancela la carga en curso para que no use el
    /// DbContext ya descartado ni muestre errores en otra pantalla (H-19).
    /// </summary>
    public void Dispose()
    {
        _cargaArticulos.Dispose();
        GC.SuppressFinalize(this);
    }
}
