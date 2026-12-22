using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Pedidos;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Clasificacion;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Proveedores;

/// <summary>
/// ViewModel para la consulta y curaduría del catálogo de distribuidores e incorporación asistida a tienda (Etapa 2.2).
/// Orquesta la vista previa del catálogo con push-down a SQL, filtros reactivos y la incorporación controlada a tienda.
/// </summary>
public partial class ImportadorCatalogosViewModel : ObservableObject, IDisposable
{
    private readonly IProveedorService _proveedorService;
    private readonly IProveedorDialogService _dialogService;
    private readonly IInventarioService _inventarioService;
    private readonly IRubroService _rubroService;
    private readonly IClasificacionCatalogoService _clasificacionCatalogoService;
    private readonly INavigationService _navigationService;
    private readonly FlujoPedirArticulos _flujoPedir;

    // Se resuelve por DI (con los servicios de clasificación de esta pantalla) y se reinicia en cada apertura del modal.
    private readonly IncorporarArticulosModalViewModel _incorporarModalViewModel;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ImportadorCatalogosViewModel> _logger;

    /// <summary>
    /// Antigüedad a partir de la cual la lista del proveedor se marca como desactualizada: una lista vieja y barata
    /// es la trampa que motivó A-2 del Track 4.3.
    /// </summary>
    public const int DiasListaDesactualizada = 30;

    private static readonly TimeSpan EsperaBusqueda = TimeSpan.FromMilliseconds(250);

    // Serializa las cargas del catálogo sobre el DbContext de esta pantalla y las cancela al salir de ella (H-18, H-19).
    private readonly CargaSerializada _cargaCatalogo;

    // Las opciones de los filtros de Categoría y Marca se cargan con la primera página de cada apertura de la pantalla,
    // no con cada cambio de página.
    private bool _opcionesDeFiltroCargadas;
    private bool _inicializando;

    // ------------------------------------------------------------------ //
    // Proveedor activo y selección                                       //
    // ------------------------------------------------------------------ //

    public ObservableCollection<ProveedorDto> ProveedoresDisponibles { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneProveedorActivo))]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    [NotifyCanExecuteChangedFor(nameof(ClasificarCatalogoTodoCommand))]
    private ProveedorDto? _proveedorActivo;

    public bool TieneProveedorActivo => ProveedorActivo != null;

    /// <summary>Fecha (hora local) de la última planilla importada del proveedor activo; nula si no tiene catálogo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoUltimaPlanilla))]
    [NotifyPropertyChangedFor(nameof(ListaDesactualizada))]
    private DateTime? _fechaUltimaPlanilla;

    /// <summary>Días transcurridos desde la última planilla, en días calendario locales.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoUltimaPlanilla))]
    [NotifyPropertyChangedFor(nameof(ListaDesactualizada))]
    private int? _diasDesdeUltimaPlanilla;

    public string TextoUltimaPlanilla => FechaUltimaPlanilla is { } fecha && DiasDesdeUltimaPlanilla is { } dias
        ? $"Última planilla: {fecha:dd/MM/yyyy} ({TextoAntiguedad(dias)})"
        : "Todavía no se importó ninguna planilla de este proveedor";

    public bool ListaDesactualizada => DiasDesdeUltimaPlanilla > DiasListaDesactualizada;

    public string AvisoListaDesactualizada { get; } =
        $"La lista tiene más de {DiasListaDesactualizada} días: sus costos pueden no estar vigentes. Importe una planilla nueva antes de pedir.";

    // ------------------------------------------------------------------ //
    // Estado del importador y progreso                                   //
    // ------------------------------------------------------------------ //

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    [NotifyCanExecuteChangedFor(nameof(ClasificarCatalogoTodoCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeEstado))]
    private string? _mensajeEstado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeError))]
    private string? _mensajeError;

    public bool TieneMensajeEstado => !string.IsNullOrWhiteSpace(MensajeEstado);
    public bool TieneMensajeError => !string.IsNullOrWhiteSpace(MensajeError);

    [ObservableProperty]
    private ResultadoImportacionDto? _ultimoResultado;

    [ObservableProperty]
    private bool _tieneItemsSeleccionados;

    [ObservableProperty]
    private bool? _seleccionarTodos = false;

    private bool _isUpdatingSeleccionarTodos;

    /// <summary>Ítems marcados en la página actual; la barra de acciones masivas lo muestra.</summary>
    public int CantidadSeleccionados => ItemsCatalogo.Count(i => i.EstaSeleccionado);

    /// <summary>
    /// Marcados que todavía no son fuente de un artículo: los únicos que "Incorporar a tienda" puede llevar al modal. La
    /// selección es común a Pedir (vale para cualquier ítem) e Incorporar, así que cada acción filtra con su regla.
    /// </summary>
    public int CantidadIncorporables => ItemsCatalogo.Count(i => i.EstaSeleccionado && !i.EstaVinculado);

    public bool PuedeIncorporar => CantidadIncorporables > 0;

    public string TextoIncorporar => PuedeIncorporar
        ? $"Incorporar a tienda ({CantidadIncorporables})"
        : "Incorporar a tienda";

    /// <summary>
    /// Con todo lo marcado ya en la tienda, el botón deshabilitado explica por qué en lugar de dejar adivinar.
    /// </summary>
    public string TooltipIncorporar => CantidadSeleccionados > 0 && !PuedeIncorporar
        ? "Los ítems seleccionados ya están en la tienda"
        : "Incorporar a la tienda los ítems seleccionados que todavía no están";

    public bool PuedeImportar => TieneProveedorActivo && !IsBusy;

    /// <summary>Solo el Gerente y el Encargado ven las acciones de pedir (A-14).</summary>
    public bool PuedePedir => _flujoPedir.PuedePedir;

    // ------------------------------------------------------------------ //
    // Catálogo importado, filtros y paginación                            //
    // ------------------------------------------------------------------ //

    public ObservableCollection<CatalogoProveedorDto> ItemsCatalogo { get; } = new();

    /// <summary>
    /// Filtro de la columna Estado: "Sin incorporar" y "Ya en tienda". El backend recibe un solo
    /// <see cref="EstadoVinculacionCatalogoEnum"/>, así que se traduce en <see cref="AlAplicarFiltroEstado"/>.
    /// </summary>
    public FiltroColumnaViewModel FiltroEstadoVinculacion { get; } = new("Estado");

    /// <summary>
    /// Filtros de las columnas Categoría y Marca (R8, M-78): las categorías agrupadas por rubro y los centinelas
    /// <see cref="ConsultaCatalogoProveedorDto.IdSinCategoria"/> / <see cref="ConsultaCatalogoProveedorDto.IdSinMarca"/>.
    /// Filtran por la clasificación sugerida (M-72); los ítems pendientes no coinciden con ninguno.
    /// </summary>
    public FiltroColumnaViewModel FiltroCategoria { get; } = new("Categoría");

    public FiltroColumnaViewModel FiltroMarca { get; } = new("Marca");

    [ObservableProperty]
    private string _textoBusquedaCatalogo = string.Empty;

    [ObservableProperty]
    private EstadoVinculacionCatalogoEnum _filtroEstado = EstadoVinculacionCatalogoEnum.Todos;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeRetrocederPagina))]
    [NotifyPropertyChangedFor(nameof(PuedeAvanzarPagina))]
    private int _paginaActual = 1;

    [ObservableProperty]
    private int _totalItemsCatalogo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeAvanzarPagina))]
    private int _totalPaginas = 1;

    [ObservableProperty]
    private int _tamanoPagina = 50;

    public IReadOnlyList<int> TamanosPaginaDisponibles { get; } = new[] { 20, 50, 100 };

    public bool PuedeRetrocederPagina => PaginaActual > 1;

    public bool PuedeAvanzarPagina => PaginaActual < TotalPaginas;

    public bool HayFiltrosActivos =>
        !string.IsNullOrWhiteSpace(TextoBusquedaCatalogo) ||
        FiltroEstado != EstadoVinculacionCatalogoEnum.Todos ||
        FiltroCategoria.HayFiltroActivo ||
        FiltroMarca.HayFiltroActivo;

    private readonly IConfiguracionComercialService? _configuracionComercial;

    public ImportadorCatalogosViewModel(
        IProveedorService proveedorService,
        IProveedorDialogService dialogService,
        IInventarioService inventarioService,
        IRubroService rubroService,
        IClasificacionCatalogoService clasificacionCatalogoService,
        INavigationService navigationService,
        IncorporarArticulosModalViewModel incorporarModalViewModel,
        FlujoPedirArticulos flujoPedir,
        TimeProvider reloj,
        ILogger<ImportadorCatalogosViewModel> logger,
        IConfiguracionComercialService? configuracionComercial = null)
    {
        _configuracionComercial = configuracionComercial;
        _incorporarModalViewModel = incorporarModalViewModel ?? throw new ArgumentNullException(nameof(incorporarModalViewModel));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _inventarioService = inventarioService ?? throw new ArgumentNullException(nameof(inventarioService));
        _rubroService = rubroService ?? throw new ArgumentNullException(nameof(rubroService));
        _clasificacionCatalogoService = clasificacionCatalogoService ?? throw new ArgumentNullException(nameof(clasificacionCatalogoService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _flujoPedir = flujoPedir ?? throw new ArgumentNullException(nameof(flujoPedir));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _cargaCatalogo = new CargaSerializada(_logger);

        FiltroEstadoVinculacion.CargarOpciones(
        [
            new OpcionFiltroColumna((int)EstadoVinculacionCatalogoEnum.SinIncorporar, "Sin incorporar"),
            new OpcionFiltroColumna((int)EstadoVinculacionCatalogoEnum.YaEnTienda, "Ya en tienda")
        ]);
        FiltroEstadoVinculacion.Aplicado += AlAplicarFiltroEstado;
        FiltroCategoria.Aplicado += AlAplicarFiltroDeColumna;
        FiltroMarca.Aplicado += AlAplicarFiltroDeColumna;
    }

    private void AlAplicarFiltroDeColumna(object? sender, EventArgs e)
    {
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
        PaginaActual = 1;
        _ = CargarCatalogoAsync();
    }

    /// <summary>
    /// Traduce lo aplicado en el filtro de columna al enum del backend: exactamente una opción marcada la elige;
    /// ninguna o ambas equivalen a no filtrar (<see cref="EstadoVinculacionCatalogoEnum.Todos"/>).
    /// </summary>
    private void AlAplicarFiltroEstado(object? sender, EventArgs e)
    {
        var aplicados = FiltroEstadoVinculacion.IdsAplicados;
        FiltroEstado = aplicados.Count == 1
            ? (EstadoVinculacionCatalogoEnum)aplicados[0]
            : EstadoVinculacionCatalogoEnum.Todos;
    }

    [RelayCommand(CanExecute = nameof(HayFiltrosActivos))]
    private void LimpiarFiltros()
    {
        bool habiaFiltroDeClasificacion = FiltroCategoria.HayFiltroActivo || FiltroMarca.HayFiltroActivo;

        TextoBusquedaCatalogo = string.Empty;
        FiltroEstadoVinculacion.QuitarFiltro();
        FiltroCategoria.QuitarFiltro();
        FiltroMarca.QuitarFiltro();
        FiltroEstado = EstadoVinculacionCatalogoEnum.Todos;
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();

        // Quitar estos filtros no avisa (QuitarFiltro): si eran lo único activo, nadie más dispara la consulta.
        if (habiaFiltroDeClasificacion)
        {
            PaginaActual = 1;
            _ = CargarCatalogoAsync();
        }
    }

    /// <summary>Quita la marca de todos los ítems de la página ("Cancelar selección" de la barra de acciones masivas).</summary>
    [RelayCommand]
    private void LimpiarSeleccion()
    {
        SeleccionarTodos = false;
    }

    public async Task CargarProveedoresDisponiblesAsync(int? idProveedorSeleccionar = null)
    {
        try
        {
            var proveedores = await Task.Run(() => _proveedorService.ListarProveedoresAsync());
            ProveedoresDisponibles.Clear();
            foreach (var p in proveedores)
            {
                ProveedoresDisponibles.Add(p);
            }

            if (idProveedorSeleccionar.HasValue)
            {
                ProveedorActivo = ProveedoresDisponibles.FirstOrDefault(p => p.IdProveedor == idProveedorSeleccionar.Value);
            }
            else if (ProveedorActivo == null && ProveedoresDisponibles.Count > 0)
            {
                ProveedorActivo = ProveedoresDisponibles[0];
            }
            else if (ProveedorActivo != null)
            {
                ProveedorActivo = ProveedoresDisponibles.FirstOrDefault(p => p.IdProveedor == ProveedorActivo.IdProveedor);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al cargar la lista de proveedores disponibles");
            MensajeError = "No se pudo cargar la lista de proveedores.";
        }
    }

    public async Task InicializarAsync(ProveedorDto? proveedor = null)
    {
        // La carga la hace este método, una sola vez y al final. Sin esto, asignar el proveedor lanzaba otra sin esperarla
        // y las dos competían: según cuál llegara antes, la base se consultaba una o dos veces.
        _inicializando = true;
        try
        {
            await CargarProveedoresDisponiblesAsync(proveedor?.IdProveedor);
            if (proveedor != null)
            {
                if (!ProveedoresDisponibles.Any(p => p.IdProveedor == proveedor.IdProveedor))
                {
                    ProveedoresDisponibles.Add(proveedor);
                }
                ProveedorActivo = proveedor;
            }
        }
        finally
        {
            _inicializando = false;
        }

        PaginaActual = 1;
        _opcionesDeFiltroCargadas = false;
        if (ProveedorActivo != null)
        {
            await CargarCatalogoAsync();
        }
    }

    public void Inicializar(ProveedorDto? proveedor = null)
    {
        _ = InicializarAsync(proveedor);
    }

    partial void OnProveedorActivoChanged(ProveedorDto? value)
    {
        PaginaActual = 1;
        LimpiarItemsCatalogo();
        TotalItemsCatalogo = 0;
        TotalPaginas = 1;
        MensajeError = null;
        MensajeEstado = null;
        UltimoResultado = null;
        TieneItemsSeleccionados = false;
        SeleccionarTodos = false;
        MostrarUltimaPlanilla(null);

        if (value != null && !_inicializando)
        {
            _ = CargarCatalogoAsync();
        }
    }

    partial void OnTamanoPaginaChanged(int value)
    {
        PaginaActual = 1;
        _ = CargarCatalogoAsync();
    }

    partial void OnFiltroEstadoChanged(EstadoVinculacionCatalogoEnum value)
    {
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
        PaginaActual = 1;
        _ = CargarCatalogoAsync();
    }

    partial void OnTextoBusquedaCatalogoChanged(string value)
    {
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
        PaginaActual = 1;
        _ = CargarCatalogoConEsperaAsync(EsperaBusqueda);
    }

    // ------------------------------------------------------------------ //
    // Comandos de Importación                                            //
    // ------------------------------------------------------------------ //

    [RelayCommand]
    private async Task ImportarPlanillaAsync()
    {
        if (ProveedorActivo is null)
        {
            return;
        }

        var resultado = await _dialogService.AbrirImportarPlanillaAsync(ProveedorActivo);
        if (resultado != null)
        {
            UltimoResultado = resultado;
            MensajeEstado = $"Importación completada: {resultado.NuevosRegistros} nuevos, {resultado.PreciosActualizados} precios actualizados, {resultado.FilasConError} errores.";

            // La importación guardó la preferencia del proveedor; los ítems nuevos quedan pendientes y se clasifican acá,
            // antes de recargar (M-79). Si se cancela o falla, la importación igual quedó hecha.
            if (resultado.ClasificaCatalogo && await ClasificarCatalogoAsync(soloPendientes: true) is { } clasificacion)
            {
                InformarClasificacion(clasificacion, soloPendientes: true);
            }

            await RecargarTrasOperacionAsync(resultado.ClasificaCatalogo);
        }
    }

    // ------------------------------------------------------------------ //
    // Clasificación del catálogo (Track 6.6, Fase 8)                     //
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Enlace "Ver sin categoría" junto al resumen de una clasificación que dejó ítems sin categoría (M-81). Se oculta
    /// cuando el aviso cambia o se borra, para que nunca acompañe a un mensaje de otra operación.
    /// </summary>
    [ObservableProperty]
    private bool _mostrarVerSinCategoria;

    partial void OnMensajeEstadoChanged(string? value)
    {
        MostrarVerSinCategoria = false;
    }

    /// <summary>Botón "Clasificar catálogo": reclasifica todos los ítems del proveedor con las reglas actuales (M-75).</summary>
    [RelayCommand(CanExecute = nameof(PuedeImportar))]
    private async Task ClasificarCatalogoTodoAsync()
    {
        MensajeEstado = null;
        if (await ClasificarCatalogoAsync(soloPendientes: false) is { } resultado)
        {
            InformarClasificacion(resultado, soloPendientes: false);
            await RecargarTrasOperacionAsync(clasificaCatalogo: true);
        }
    }

    /// <summary>
    /// Filtra la grilla por "Sin categoría": los ítems que ninguna regla reconoce, para completar los diccionarios (M-74).
    /// Reemplaza solo el filtro de Categoría; la búsqueda y los demás filtros siguen como estaban.
    /// </summary>
    [RelayCommand]
    private void VerSinCategoria()
    {
        FiltroCategoria.AplicarIds([ConsultaCatalogoProveedorDto.IdSinCategoria]);
        MostrarVerSinCategoria = false;
    }

    /// <summary>
    /// Suma al aviso el resumen de la clasificación (M-81). Tras una reimportación el total son solo los ítems nuevos o
    /// modificados, y el texto lo dice para que no parezca que el resto del catálogo quedó sin clasificar.
    /// </summary>
    private void InformarClasificacion(ResultadoClasificacionCatalogoDto resultado, bool soloPendientes)
    {
        AgregarMensajeEstado(DescribirClasificacion(resultado, soloPendientes));
        MostrarVerSinCategoria = resultado.SinCategoria > 0;
    }

    private static string DescribirClasificacion(ResultadoClasificacionCatalogoDto resultado, bool soloPendientes)
    {
        int total = resultado.ItemsClasificados;
        if (total == 0)
        {
            return soloPendientes
                ? "No había ítems nuevos o modificados para clasificar."
                : "El catálogo no tiene ítems para clasificar.";
        }

        string encabezado;
        if (soloPendientes)
        {
            encabezado = total == 1
                ? "Se clasificó 1 ítem nuevo o modificado:"
                : $"Se clasificaron {total} ítems nuevos o modificados:";
        }
        else
        {
            encabezado = total == 1 ? "Catálogo clasificado: 1 ítem," : $"Catálogo clasificado: {total} ítems,";
        }

        string texto = $"{encabezado} {resultado.ConCategoria} con categoría y {resultado.ConMarca} con marca.";
        if (resultado.SinCategoria > 0)
        {
            texto += resultado.SinCategoria == 1
                ? " 1 quedó sin categoría."
                : $" {resultado.SinCategoria} quedaron sin categoría.";
        }

        return texto;
    }

    private void AgregarMensajeEstado(string texto)
    {
        MensajeEstado = TieneMensajeEstado ? $"{MensajeEstado} {texto}" : texto;
    }

    /// <summary>
    /// Camino único de la clasificación (M-79): la reimportación (<paramref name="soloPendientes"/>) y el botón pasan por
    /// acá. Si hay valores del proveedor sin equivalencia, primero ofrece asociarlos (M-80): <b>cancelar ese diálogo
    /// aborta la clasificación</b>, los ítems siguen pendientes y el aviso lo dice. Devuelve el resumen si se clasificó;
    /// si falla, <c>null</c> con el error en <see cref="MensajeError"/>. No recarga la grilla: lo hace quien la llama.
    /// </summary>
    /// <remarks>
    /// Los dos accesos a datos esperan su turno en la fila de la pantalla y corren fuera del Dispatcher: el DbContext es
    /// uno solo (Ley 4, H-19). Sin D-5 el diálogo se abre igual, en solo lectura, como el paso 1 de la incorporación: el
    /// usuario puede clasificar con las reglas de descripción sin asociar nada.
    /// </remarks>
    private async Task<ResultadoClasificacionCatalogoDto?> ClasificarCatalogoAsync(bool soloPendientes)
    {
        if (ProveedorActivo is not { } proveedor)
        {
            return null;
        }

        int idProveedor = proveedor.IdProveedor;
        MensajeError = null;
        IsBusy = true;
        try
        {
            IReadOnlyList<ValorSinTraducirDto>? valores = null;
            Exception? error = null;
            await _cargaCatalogo.EjecutarOperacionAsync(
                token => Task.Run(() => _clasificacionCatalogoService.ObtenerValoresSinTraducirAsync(idProveedor, token), token),
                v => valores = v,
                ex => error = ex);

            if (valores is null)
            {
                InformarErrorDeClasificacion(error);
                return null;
            }

            if (valores.Count > 0)
            {
                // El diálogo es modal: mientras está abierto no hay nada en curso que mostrar.
                IsBusy = false;
                bool continuar = await _dialogService.AbrirAsociarValoresCatalogoAsync(proveedor, valores);
                IsBusy = true;
                if (!continuar)
                {
                    AgregarMensajeEstado("La clasificación se canceló: los ítems siguen pendientes.");
                    return null;
                }
            }

            ResultadoClasificacionCatalogoDto? resultado = null;
            await _cargaCatalogo.EjecutarOperacionAsync(
                token => Task.Run(() => _clasificacionCatalogoService.ClasificarAsync(idProveedor, soloPendientes, token), token),
                r => resultado = r,
                ex => error = ex);

            if (resultado is null)
            {
                InformarErrorDeClasificacion(error);
            }

            return resultado;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Sin error, el acceso se descartó al salir de la pantalla: no hay nada que informar.</summary>
    private void InformarErrorDeClasificacion(Exception? error)
    {
        switch (error)
        {
            case null:
                return;

            case ValidationException validacion:
                MensajeError = string.Join(" ", validacion.Errors.Select(e => e.ErrorMessage));
                return;

            case DomainException dominio:
                MensajeError = dominio.Message;
                return;

            default:
                _logger.LogError(error, "Error al clasificar el catálogo del proveedor");
                MensajeError = "No se pudo clasificar el catálogo.";
                return;
        }
    }

    /// <summary>
    /// Vuelve a la primera página tras importar o clasificar. Si la preferencia de clasificar del proveedor activo
    /// cambió, relee la lista de proveedores (que vuelve a seleccionarlo y recarga la grilla) para que el interruptor de
    /// la próxima importación arranque con el valor guardado. Esa relectura limpia los avisos de la pantalla, así que se
    /// restauran.
    /// </summary>
    private async Task RecargarTrasOperacionAsync(bool clasificaCatalogo)
    {
        if (ProveedorActivo is not { } proveedor)
        {
            return;
        }

        var resultado = UltimoResultado;
        var estado = MensajeEstado;
        var error = MensajeError;
        bool verSinCategoria = MostrarVerSinCategoria;

        PaginaActual = 1;
        if (proveedor.ClasificaCatalogo != clasificaCatalogo)
        {
            await CargarProveedoresDisponiblesAsync(proveedor.IdProveedor);
        }
        else
        {
            await CargarCatalogoAsync();
        }

        UltimoResultado = resultado;
        MensajeEstado = estado;
        MensajeError = error;
        MostrarVerSinCategoria = verSinCategoria;
    }

    // ------------------------------------------------------------------ //
    // Explorador de Catálogo y Paginación en Servidor                    //
    // ------------------------------------------------------------------ //

    [RelayCommand]
    public Task CargarCatalogoAsync(CancellationToken cancellationToken = default)
    {
        return CargarCatalogoConEsperaAsync(TimeSpan.Zero, cancellationToken);
    }

    /// <summary>
    /// Carga una página del catálogo a través de <see cref="CargaSerializada"/>: cada carga nueva cancela la
    /// anterior y espera a que libere el DbContext de la pantalla, y solo la vigente actualiza la grilla (H-18, H-19).
    /// </summary>
    private async Task CargarCatalogoConEsperaAsync(TimeSpan espera, CancellationToken cancellationToken = default)
    {
        if (ProveedorActivo is null)
        {
            return;
        }

        var consulta = new ConsultaCatalogoProveedorDto
        {
            IdProveedor = ProveedorActivo.IdProveedor,
            TerminoBusqueda = TextoBusquedaCatalogo,
            EstadoVinculacion = FiltroEstado,
            IdsCategoria = FiltroCategoria.IdsAplicados,
            IdsMarca = FiltroMarca.IdsAplicados,
            Pagina = PaginaActual,
            TamañoPagina = TamanoPagina
        };

        IsBusy = true;
        MensajeError = null;

        bool cargarOpciones = !_opcionesDeFiltroCargadas;

        await _cargaCatalogo.EjecutarAsync(
            token => Task.Run(
                async () =>
                {
                    // Secuenciales: comparten el DbContext de la pantalla.
                    OpcionesDeFiltro? opciones = null;
                    if (cargarOpciones)
                    {
                        var rubros = await _rubroService.ListarAsync(null, token);
                        var categorias = await _inventarioService.ListarCategoriasAsync(token);
                        var marcas = await _inventarioService.ListarMarcasAsync(token);
                        opciones = new OpcionesDeFiltro(rubros, categorias, marcas);
                    }

                    var pagina = await _proveedorService.ListarItemsCatalogoAsync(consulta, token);
                    return (Opciones: opciones, Pagina: pagina);
                },
                token),
            resultado =>
            {
                if (resultado.Opciones is { } opciones)
                {
                    CargarOpcionesDeFiltro(opciones);
                    _opcionesDeFiltroCargadas = true;
                }

                MostrarCatalogo(resultado.Pagina);
            },
            ex =>
            {
                _logger.LogError(ex, "Error al cargar catálogo del proveedor");
                MensajeError = "No se pudo cargar el catálogo.";
            },
            espera,
            cancellationToken);

        IsBusy = _cargaCatalogo.EnCurso;
    }

    private sealed record OpcionesDeFiltro(
        IReadOnlyList<RubroDto> Rubros,
        IReadOnlyList<CategoriaDto> Categorias,
        IReadOnlyList<MarcaDto> Marcas);

    /// <summary>
    /// Opciones de los filtros de columna: las categorías agrupadas por rubro (orden alfabético de rubro y de categoría),
    /// más "Sin categoría", y las marcas, más "Sin marca" (M-78).
    /// </summary>
    private void CargarOpcionesDeFiltro(OpcionesDeFiltro opciones)
    {
        var nombresRubro = opciones.Rubros.ToDictionary(r => r.IdRubro, r => r.NombreRubro);
        var categorias = opciones.Categorias
            .Select(c => new OpcionFiltroColumna(
                c.IdCategoria,
                c.NombreCategoria,
                nombresRubro.GetValueOrDefault(c.IdRubro, "Sin rubro")))
            .OrderBy(o => o.Grupo, StringComparer.CurrentCulture)
            .ThenBy(o => o.Nombre, StringComparer.CurrentCulture);
        FiltroCategoria.CargarOpciones(
        [
            new OpcionFiltroColumna(ConsultaCatalogoProveedorDto.IdSinCategoria, "Sin categoría"),
            .. categorias
        ]);

        FiltroMarca.CargarOpciones(
        [
            new OpcionFiltroColumna(ConsultaCatalogoProveedorDto.IdSinMarca, "Sin marca"),
            .. opciones.Marcas.Select(m => new OpcionFiltroColumna(m.IdMarca, m.NombreMarca))
        ]);
    }

    private void MostrarCatalogo(CatalogoPaginadoDto resultado)
    {
        LimpiarItemsCatalogo();
        foreach (var item in resultado.Items)
        {
            item.PropertyChanged += Item_PropertyChanged;
            ItemsCatalogo.Add(item);
        }

        TotalItemsCatalogo = resultado.TotalRegistros;
        TotalPaginas = Math.Max(1, resultado.TotalPaginas);
        MostrarUltimaPlanilla(resultado.FechaUltimaPlanilla);

        _isUpdatingSeleccionarTodos = true;
        try
        {
            SeleccionarTodos = false;
            TieneItemsSeleccionados = false;
        }
        finally
        {
            _isUpdatingSeleccionarTodos = false;
        }

        OnPropertyChanged(nameof(PuedeRetrocederPagina));
        OnPropertyChanged(nameof(PuedeAvanzarPagina));
    }

    [RelayCommand]
    public async Task PrimeraPaginaAsync()
    {
        if (PaginaActual != 1)
        {
            PaginaActual = 1;
            await CargarCatalogoAsync();
        }
    }

    [RelayCommand]
    public async Task PaginaAnteriorAsync()
    {
        if (PuedeRetrocederPagina)
        {
            PaginaActual--;
            await CargarCatalogoAsync();
        }
    }

    [RelayCommand]
    public async Task PaginaSiguienteAsync()
    {
        if (PuedeAvanzarPagina)
        {
            PaginaActual++;
            await CargarCatalogoAsync();
        }
    }

    [RelayCommand]
    public async Task UltimaPaginaAsync()
    {
        if (PaginaActual != TotalPaginas)
        {
            PaginaActual = TotalPaginas;
            await CargarCatalogoAsync();
        }
    }

    /// <summary>Va a una página puntual (los números de la barra de paginación); fuera de rango no hace nada.</summary>
    [RelayCommand]
    public async Task IrAPaginaAsync(int pagina)
    {
        if (pagina >= 1 && pagina <= TotalPaginas && pagina != PaginaActual)
        {
            PaginaActual = pagina;
            await CargarCatalogoAsync();
        }
    }

    // ------------------------------------------------------------------ //
    // Curaduría y Vinculación Asistida (RF-05)                           //
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Abre el diálogo para dar de alta a mano un ítem en el catálogo del proveedor activo. Si se guardó, recarga la
    /// grilla; si se cancela, no toca nada.
    /// </summary>
    [RelayCommand]
    private async Task NuevoItemCatalogoAsync()
    {
        if (ProveedorActivo is null)
        {
            return;
        }

        var creado = await _dialogService.AbrirNuevoItemCatalogoAsync(ProveedorActivo);
        if (creado is null)
        {
            return;
        }

        MensajeEstado = $"Ítem {creado.CodigoProveedor} agregado al catálogo.";
        await CargarCatalogoAsync();
    }

    /// <summary>
    /// Doble clic en una fila: abre la edición de ese ítem. Si se guardó, recarga la página actual.
    /// </summary>
    [RelayCommand]
    private async Task EditarItemCatalogoAsync(CatalogoProveedorDto? item)
    {
        if (item is null || !await _dialogService.AbrirEditarItemCatalogoAsync(item))
        {
            return;
        }

        MensajeEstado = $"Ítem {item.CodigoProveedor} actualizado.";
        await CargarCatalogoAsync();
    }

    /// <summary>
    /// Da de baja un ítem del catálogo tras confirmar. Un ítem que es fuente de un artículo no se puede eliminar: la
    /// grilla ya deshabilita el botón y el servicio lo rechaza igual, con un mensaje que se muestra como error.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeEliminarItemCatalogo))]
    private async Task EliminarItemCatalogoAsync(CatalogoProveedorDto? item)
    {
        if (item is null || !await _dialogService.ConfirmarEliminacionItemCatalogoAsync(item))
        {
            return;
        }

        try
        {
            await _proveedorService.EliminarItemCatalogoAsync(item.Id);
        }
        catch (DomainException dominio)
        {
            MensajeError = dominio.Message;
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo eliminar el ítem {Id} del catálogo.", item.Id);
            MensajeError = "No se pudo eliminar el ítem del catálogo.";
            return;
        }

        MensajeEstado = $"Ítem {item.CodigoProveedor} eliminado del catálogo.";
        await CargarCatalogoAsync();
    }

    private static bool PuedeEliminarItemCatalogo(CatalogoProveedorDto? item)
    {
        return item is { EstaVinculado: false };
    }

    [RelayCommand]
    private async Task VincularArticuloAsync(CatalogoProveedorDto? item)
    {
        if (item is null)
        {
            return;
        }

        var vinculado = await _dialogService.AbrirSelectorVinculacionArticuloAsync(item);
        if (vinculado)
        {
            _dialogService.MostrarAviso(
                $"Artículo vinculado con éxito al código {item.CodigoProveedor}.",
                TipoAvisoFlotanteEnum.Exito);
            await CargarCatalogoAsync();
        }
    }

    /// <summary>
    /// "+" de una fila sin incorporar: abre el modal de incorporación con ese único ítem (RF-05).
    /// </summary>
    [RelayCommand]
    private async Task IncorporarItemAsync(CatalogoProveedorDto? item)
    {
        if (item is null || item.EstaVinculado || ProveedorActivo is null)
        {
            return;
        }

        MensajeError = null;
        if (await IncorporarAsync([item]))
        {
            await CargarCatalogoAsync();
        }
    }

    [RelayCommand]
    private async Task IncorporarSeleccionadosAsync(IList<CatalogoProveedorDto>? itemsSeleccionadosParam)
    {
        var itemsSeleccionados = (itemsSeleccionadosParam != null && itemsSeleccionadosParam.Count > 0)
            ? itemsSeleccionadosParam
            : ItemsCatalogo.Where(i => i.EstaSeleccionado).ToList();

        if (itemsSeleccionados is null || itemsSeleccionados.Count == 0 || ProveedorActivo is null)
        {
            MensajeError = "Seleccione al menos un artículo del catálogo para incorporar.";
            return;
        }

        // Al modal solo entran los que aún no están en la tienda: no se clasifica ni se pone margen a lo que el servicio
        // va a omitir. El servicio igual vuelve a verificarlo (defensa en profundidad, H-11).
        var incorporables = itemsSeleccionados.Where(i => !i.EstaVinculado).ToList();
        if (incorporables.Count == 0)
        {
            MensajeError = "Los ítems seleccionados ya están en la tienda.";
            return;
        }

        MensajeError = null;
        if (!await IncorporarAsync(incorporables))
        {
            return;
        }

        TieneItemsSeleccionados = false;
        SeleccionarTodos = false;
        await CargarCatalogoAsync();
    }

    /// <summary>
    /// Abre el modal de incorporación con los ítems y, si el usuario confirma, los incorpora a la tienda (RF-05). Lo
    /// comparten "Incorporar seleccionados", el "+" de cada fila y el primer paso de "Pedir" (G5). Lo incorporado se
    /// confirma con un aviso flotante (y otro con las reglas propuestas, si las hay). Devuelve <c>false</c> si el usuario
    /// canceló o falló (el error queda en <see cref="MensajeError"/>).
    /// </summary>
    /// <remarks>
    /// Los dos accesos a datos (los diccionarios antes del modal y la incorporación después) esperan su turno en la
    /// fila de la pantalla y corren fuera del Dispatcher: el DbContext es uno solo y no admite dos operaciones a la vez
    /// (Ley 4, H-19). Si se sale de la pantalla, la fila los descarta sin informar error.
    /// </remarks>
    private async Task<bool> IncorporarAsync(IList<CatalogoProveedorDto> items)
    {
        (IReadOnlyList<CategoriaDto> Categorias, IReadOnlyList<MarcaDto> Marcas, RedondeoPrecioEnum Redondeo, decimal PorcentajeGanancia)? diccionarios = null;
        Exception? error = null;
        await _cargaCatalogo.EjecutarOperacionAsync(
            token => Task.Run(
                async () =>
                {
                    // Secuenciales: comparten el DbContext.
                    var categorias = await _inventarioService.ListarCategoriasAsync(token);
                    var marcas = await _inventarioService.ListarMarcasAsync(token);

                    // Política global de redondeo (D-38) para la vista previa de precio del modal.
                    var redondeo = _configuracionComercial is null
                        ? RedondeoPrecioEnum.EnteroMasCercano
                        : await _configuracionComercial.ObtenerRedondeoPrecioAsync(token);

                    // Markup predeterminado que el Gerente configuró en Ajustes: precarga el modal.
                    var porcentajeGanancia = _configuracionComercial is null
                        ? ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica
                        : await _configuracionComercial.ObtenerPorcentajeGananciaPredeterminadoAsync(token);
                    return (Categorias: categorias, Marcas: marcas, Redondeo: redondeo, PorcentajeGanancia: porcentajeGanancia);
                },
                token),
            d => diccionarios = d,
            ex => error = ex);

        if (diccionarios is not { } d)
        {
            InformarErrorDeIncorporacion(error);
            return false;
        }

        var modalVm = _incorporarModalViewModel;
        modalVm.Inicializar(d.Categorias, d.Marcas, items, d.Redondeo, d.PorcentajeGanancia);

        if (!_dialogService.MostrarIncorporacion(modalVm))
        {
            return false;
        }

        var dto = modalVm.ObtenerDto();
        (ResultadoIncorporacionDto Resultado, string? AvisoReglas)? incorporacion = null;
        IsBusy = true;
        try
        {
            await _cargaCatalogo.EjecutarOperacionAsync(
                async token =>
                {
                    var resultado = await Task.Run(() => _proveedorService.IncorporarArticulosATiendaAsync(dto, token), token);

                    // Aviso no bloqueante de reglas nuevas para revisar (Track 6.6, paso 6.8): un fallo no afecta lo
                    // ya incorporado. Va en el mismo turno porque también usa el DbContext de la pantalla.
                    string? avisoReglas = await modalVm.ObtenerAvisoReglasPropuestasAsync();
                    return (Resultado: resultado, AvisoReglas: avisoReglas);
                },
                r => incorporacion = r,
                ex => error = ex);
        }
        finally
        {
            IsBusy = false;
        }

        if (incorporacion is not { } hecho)
        {
            InformarErrorDeIncorporacion(error);
            return false;
        }

        // Confirmación y guía no interrumpen: avisos flotantes (los errores siguen en pantalla, más arriba).
        _dialogService.MostrarAviso(DescribirIncorporacion(hecho.Resultado), TipoAvisoFlotanteEnum.Exito);
        if (hecho.AvisoReglas is { } avisoReglas)
        {
            _dialogService.MostrarAviso(avisoReglas, TipoAvisoFlotanteEnum.Informacion);
        }

        return true;
    }

    private static string DescribirIncorporacion(ResultadoIncorporacionDto resultado)
    {
        return resultado.OmitidosYaVinculados > 0
            ? $"{resultado.Incorporados} artículo(s) incorporados a la tienda. {resultado.OmitidosYaVinculados} omitido(s) porque ya estaban en la tienda."
            : $"{resultado.Incorporados} artículo(s) incorporados a la tienda correctamente.";
    }

    /// <summary>Sin error, el acceso se descartó al salir de la pantalla: no hay nada que informar.</summary>
    private void InformarErrorDeIncorporacion(Exception? error)
    {
        switch (error)
        {
            case null:
                return;

            case DomainException dominio:
                MensajeError = dominio.Message;
                return;

            default:
                _logger.LogError(error, "Error al incorporar artículos a tienda");
                MensajeError = "Error al incorporar artículos.";
                return;
        }
    }

    // ------------------------------------------------------------------ //
    // Pedir al proveedor (Track 4.3, A-17)                               //
    // ------------------------------------------------------------------ //

    /// <summary>"Pedir" de una fila: es un lote de uno (G4).</summary>
    [RelayCommand]
    private Task PedirItemAsync(CatalogoProveedorDto? item)
    {
        return item is null ? Task.CompletedTask : PedirAsync([item]);
    }

    [RelayCommand]
    private Task PedirSeleccionadosAsync()
    {
        var seleccionados = ItemsCatalogo.Where(i => i.EstaSeleccionado).ToList();
        if (seleccionados.Count == 0)
        {
            MensajeError = "Seleccione al menos un artículo del catálogo para pedir.";
            return Task.CompletedTask;
        }

        return PedirAsync(seleccionados);
    }

    /// <summary>
    /// Recorrido en dos pasos (A-17): si el modal de pedido informa ítems sin incorporar y el usuario elige
    /// incorporarlos, se abre el modal de incorporación y después se vuelve a pedir, ya sin la oferta. Si la
    /// incorporación se cancela, se vuelve igual con los que estaban vinculados.
    /// </summary>
    private async Task PedirAsync(IReadOnlyList<CatalogoProveedorDto> items)
    {
        if (!PuedePedir)
        {
            return;
        }

        MensajeError = null;
        MensajeEstado = null;
        var ids = items.Select(i => i.Id).ToList();

        var resultado = await _flujoPedir.PedirAsync(ids, [], ofrecerIncorporar: true, _cargaCatalogo);

        bool incorporo = false;
        if (resultado.Accion == AccionPedirArticulosEnum.IncorporarPrimero)
        {
            // La incorporación se confirma con su propio aviso flotante; acá queda solo el resultado del pedido.
            var sinIncorporar = items.Where(i => resultado.IdsSinIncorporar.Contains(i.Id)).ToList();
            incorporo = await IncorporarAsync(sinIncorporar);

            // Si la incorporación falló, su error ya está en pantalla y no se sigue. Si se canceló, se pide igual.
            if (MensajeError is not null)
            {
                return;
            }

            resultado = await _flujoPedir.PedirAsync(ids, [], ofrecerIncorporar: false, _cargaCatalogo);
        }

        MensajeError = resultado.MensajeError;
        MensajeEstado = resultado.MensajeEstado;

        if (resultado.Accion == AccionPedirArticulosEnum.Confirmar)
        {
            foreach (var item in ItemsCatalogo)
            {
                item.EstaSeleccionado = false;
            }
        }

        // Lo incorporado cambia el estado de las filas ("En Tienda"), aunque después se cancele el pedido.
        if (incorporo)
        {
            await CargarCatalogoAsync();
        }
    }

    partial void OnSeleccionarTodosChanged(bool? value)
    {
        if (_isUpdatingSeleccionarTodos || value is null)
        {
            return;
        }

        _isUpdatingSeleccionarTodos = true;
        try
        {
            bool seleccionar = value.Value;
            foreach (var item in ItemsCatalogo)
            {
                item.EstaSeleccionado = seleccionar;
            }
            TieneItemsSeleccionados = ItemsCatalogo.Any(i => i.EstaSeleccionado);
        }
        finally
        {
            _isUpdatingSeleccionarTodos = false;
        }
    }

    /// <summary>
    /// Convierte la fecha UTC de la última planilla a la hora local y calcula su antigüedad en días calendario: una
    /// planilla importada a las 23 h de ayer es "de ayer", aunque en UTC ya sea hoy.
    /// </summary>
    private void MostrarUltimaPlanilla(DateTime? fechaUtc)
    {
        if (fechaUtc is not { } utc)
        {
            DiasDesdeUltimaPlanilla = null;
            FechaUltimaPlanilla = null;
            return;
        }

        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, _reloj.LocalTimeZone);
        DiasDesdeUltimaPlanilla = Math.Max(0, (_reloj.GetLocalNow().Date - local.Date).Days);
        FechaUltimaPlanilla = local;
    }

    private static string TextoAntiguedad(int dias)
    {
        return dias switch
        {
            0 => "hoy",
            1 => "hace 1 día",
            _ => $"hace {dias} días"
        };
    }

    private void LimpiarItemsCatalogo()
    {
        foreach (var item in ItemsCatalogo)
        {
            item.PropertyChanged -= Item_PropertyChanged;
        }
        ItemsCatalogo.Clear();
        NotificarSeleccion();
    }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CatalogoProveedorDto.EstaSeleccionado))
        {
            ActualizarEstadoSeleccion();
        }
    }

    private void ActualizarEstadoSeleccion()
    {
        var total = ItemsCatalogo.Count;
        var seleccionados = CantidadSeleccionados;
        TieneItemsSeleccionados = seleccionados > 0;
        NotificarSeleccion();

        if (!_isUpdatingSeleccionarTodos)
        {
            _isUpdatingSeleccionarTodos = true;
            try
            {
                SeleccionarTodos = total == 0 ? false : (seleccionados == total ? true : (seleccionados == 0 ? false : null));
            }
            finally
            {
                _isUpdatingSeleccionarTodos = false;
            }
        }
    }

    private void NotificarSeleccion()
    {
        OnPropertyChanged(nameof(CantidadSeleccionados));
        OnPropertyChanged(nameof(CantidadIncorporables));
        OnPropertyChanged(nameof(PuedeIncorporar));
        OnPropertyChanged(nameof(TextoIncorporar));
        OnPropertyChanged(nameof(TooltipIncorporar));
    }

    /// <summary>
    /// Lo invoca el scope de la pantalla al salir de ella: cancela la carga en curso para que no use el
    /// DbContext ya descartado ni informe errores en otra pantalla (H-19).
    /// </summary>
    public void Dispose()
    {
        _cargaCatalogo.Dispose();
        GC.SuppressFinalize(this);
    }
}
