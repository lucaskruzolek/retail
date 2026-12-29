using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Converters;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.ViewModels.Comun;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.DTOs.Reportes;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services.Monotributo;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Reportes;

/// <summary>
/// ViewModel del tablero gerencial y los reportes (IU-11, RF-24 a RF-26). Consulta cada reporte por medio de
/// <see cref="IReporteService"/> (que autoriza al Gerente, valida los filtros y convierte las fechas), guarda el
/// último resultado de cada reporte y lo presenta en tarjetas, gráficos y grillas. Exportar usa el resultado guardado,
/// sin volver a consultar la base.
/// <para>
/// No hay botón "Consultar": cada cambio de filtro (el rango aplicado en el selector de fechas, una opción de un combo)
/// consulta solo el reporte visible y descarta los resultados guardados de los demás, que dejaron de corresponder a los
/// filtros y se consultan al volver a ellos. "Limpiar filtros" vuelve todo a lo predeterminado con una sola consulta.
/// </para>
/// </summary>
public partial class DashboardViewModel : ObservableObject, IDisposable
{
    private const string TextoTodas = "Todas";
    private const string TextoTodos = "Todos";
    private const int CantidadPredeterminada = 10;
    private const int DiasPredeterminados = 90;
    private const string MensajeErrorInesperado =
        "Ocurrió un error inesperado. Intente nuevamente; si el problema continúa, avise al administrador del sistema.";

    // Serializa las consultas de la pantalla sobre su DbContext y descarta las respuestas viejas (H-18, H-19):
    // si el Gerente cambia de reporte mientras se consulta otro, solo se aplica la consulta vigente.
    private readonly CargaSerializada _carga = new();

    // Último resultado consultado de cada reporte. Al volver a una pestaña ya consultada se muestra este resultado en
    // lugar de consultar de nuevo.
    private readonly Dictionary<TipoReporteEnum, ResultadoReporteDto> _resultados = new();

    private readonly IReporteService _reporteService;
    private readonly IExportacionReportesService _exportacionService;
    private readonly IInventarioService _inventarioService;
    private readonly IUsuarioService _usuarioService;
    private readonly ICurrentUserSession _session;
    private readonly IReporteDialogService _dialogService;
    private readonly TimeProvider _reloj;
    private readonly IMonitorMonotributoService? _monitorMonotributo;
    private readonly ILogger<DashboardViewModel> _logger;

    private bool _listasCargadas;
    private bool _restableciendo;
    private bool _emisorSinMonotributo;
    private Task _consultaAutomatica = Task.CompletedTask;
    private Task _consultaAvisoMonotributo = Task.CompletedTask;

    public DashboardViewModel(
        IReporteService reporteService,
        IExportacionReportesService exportacionService,
        IInventarioService inventarioService,
        IUsuarioService usuarioService,
        ICurrentUserSession session,
        IReporteDialogService dialogService,
        TimeProvider reloj,
        ILogger<DashboardViewModel>? logger = null,
        IMonitorMonotributoService? monitorMonotributo = null,
        MonitorMonotributoViewModel? monitor = null)
    {
        _reporteService = reporteService ?? throw new ArgumentNullException(nameof(reporteService));
        _exportacionService = exportacionService ?? throw new ArgumentNullException(nameof(exportacionService));
        _inventarioService = inventarioService ?? throw new ArgumentNullException(nameof(inventarioService));
        _usuarioService = usuarioService ?? throw new ArgumentNullException(nameof(usuarioService));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
        _logger = logger ?? NullLogger<DashboardViewModel>.Instance;
        _monitorMonotributo = monitorMonotributo;
        Monotributo = monitor;

        if (monitor is not null)
        {
            // El monitor comparte el DbContext de la pantalla: sus consultas esperan su turno en la misma fila (H-19). Y lo
            // que cambia su capacidad de exportar (cargar, exportar, llegar la situación) cambia la del menú Exportar.
            monitor.UsarFila(_carga);
            monitor.PropertyChanged += AlCambiarElMonitor;
            monitor.ExportarPdfCommand.CanExecuteChanged += (_, _) => NotificarExportacion();
        }

        // El período exige los dos extremos y no admite fechas futuras (los reportes tampoco)
        FiltroPeriodo = new FiltroFechaColumnaViewModel("Período", _reloj, exigeRangoCompleto: true)
        {
            FechaMaxima = Hoy.ToDateTime(TimeOnly.MinValue)
        };
        var (desdeInicial, hastaInicial) = RangoPredeterminado();
        FiltroPeriodo.EstablecerRango(desdeInicial, hastaInicial);
        FiltroPeriodo.Aplicado += (_, _) => AlCambiarFiltro();

        Categorias = [new OpcionFiltro(null, TextoTodas)];
        Marcas = [new OpcionFiltro(null, TextoTodas)];
        Cajeros = [new OpcionFiltro(null, TextoTodos)];
        _categoriaSeleccionada = Categorias[0];
        _marcaSeleccionada = Marcas[0];
        _cajeroSeleccionado = Cajeros[0];

        ActualizarPresentacion();
    }

    // ---------------------------------------------------------------- Reporte seleccionado y filtros

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarFechas))]
    [NotifyPropertyChangedFor(nameof(MostrarAgrupacion))]
    [NotifyPropertyChangedFor(nameof(MostrarCajero))]
    [NotifyPropertyChangedFor(nameof(MostrarCategoriaYMarca))]
    [NotifyPropertyChangedFor(nameof(MostrarRankingFiltros))]
    [NotifyPropertyChangedFor(nameof(MostrarAgruparPor))]
    [NotifyPropertyChangedFor(nameof(MostrarDias))]
    [NotifyPropertyChangedFor(nameof(MostrarFiltros))]
    [NotifyPropertyChangedFor(nameof(MostrarMonotributo))]
    [NotifyPropertyChangedFor(nameof(MostrarFranjaMonotributo))]
    [NotifyPropertyChangedFor(nameof(HayFiltrosActivos))]
    [NotifyCanExecuteChangedFor(nameof(LimpiarFiltrosCommand))]
    private TipoReporteEnum _reporteSeleccionado = TipoReporteEnum.Tablero;

    /// <summary>
    /// Monitor del monotributo (IU-16), el contenido del reporte <see cref="TipoReporteEnum.Monotributo"/>; <c>null</c> si
    /// no está disponible. Lo carga este ViewModel al seleccionar la opción.
    /// </summary>
    public MonitorMonotributoViewModel? Monotributo { get; }

    /// <summary>Se muestra el monitor del monotributo en lugar de un reporte con filtros (MM-25).</summary>
    public bool MostrarMonotributo => ReporteSeleccionado == TipoReporteEnum.Monotributo;

    /// <summary>La fila de filtros se oculta entera con el monitor: el monotributo no tiene filtros (MM-25).</summary>
    public bool MostrarFiltros => !MostrarMonotributo;

    /// <summary>
    /// La opción "Monotributo" del selector se ofrece: hay monitor, salvo que ya se sepa que el emisor no es Monotributo.
    /// Si la consulta del aviso falla o todavía no terminó, la opción se muestra (MM-25).
    /// </summary>
    public bool MostrarOpcionMonotributo => Monotributo is not null && !_emisorSinMonotributo;

    /// <summary>
    /// Período de los reportes con fechas: el rango aplicado en el selector. Aplicarlo consulta el reporte visible. Los dos
    /// extremos son obligatorios y el calendario no admite días sin ventas ni futuros.
    /// </summary>
    public FiltroFechaColumnaViewModel FiltroPeriodo { get; }

    /// <summary>Primer día del período aplicado.</summary>
    public DateTime? Desde => FiltroPeriodo.DesdeAplicado;

    /// <summary>Último día del período aplicado.</summary>
    public DateTime? Hasta => FiltroPeriodo.HastaAplicado;

    [ObservableProperty]
    private AgrupacionTemporalEnum _agrupacion = AgrupacionTemporalEnum.Dia;

    [ObservableProperty]
    private AgrupacionRentabilidadEnum _agrupacionRentabilidad = AgrupacionRentabilidadEnum.Categoria;

    [ObservableProperty]
    private CriterioRankingEnum _criterio = CriterioRankingEnum.Unidades;

    [ObservableProperty]
    private int _cantidad = CantidadPredeterminada;

    [ObservableProperty]
    private int _dias = DiasPredeterminados;

    [ObservableProperty]
    private OpcionFiltro? _categoriaSeleccionada;

    [ObservableProperty]
    private OpcionFiltro? _marcaSeleccionada;

    [ObservableProperty]
    private OpcionFiltro? _cajeroSeleccionado;

    /// <summary>Opciones del combo "Cantidad" del ranking.</summary>
    public IReadOnlyList<int> CantidadesDisponibles { get; } = [5, 10, 20, 50];

    /// <summary>Opciones del combo "Días sin ventas".</summary>
    public IReadOnlyList<int> DiasDisponibles { get; } = [30, 60, 90, 180, 365];

    public ObservableCollection<OpcionFiltro> Categorias { get; }

    public ObservableCollection<OpcionFiltro> Marcas { get; }

    public ObservableCollection<OpcionFiltro> Cajeros { get; }

    public IReadOnlyList<AgrupacionTemporalEnum> Agrupaciones { get; } = Enum.GetValues<AgrupacionTemporalEnum>();

    public IReadOnlyList<AgrupacionRentabilidadEnum> AgrupacionesRentabilidad { get; } = Enum.GetValues<AgrupacionRentabilidadEnum>();

    public IReadOnlyList<CriterioRankingEnum> Criterios { get; } = Enum.GetValues<CriterioRankingEnum>();

    public int? IdCategoria => CategoriaSeleccionada?.Id;

    public int? IdMarca => MarcaSeleccionada?.Id;

    public int? IdUsuario => CajeroSeleccionado?.Id;

    // Qué filtros muestra cada reporte. Stock crítico y sin movimiento son una foto de hoy: no tienen fechas.
    public bool MostrarFechas => ReporteSeleccionado is TipoReporteEnum.Tablero or TipoReporteEnum.VentasPorPeriodo
        or TipoReporteEnum.Ranking or TipoReporteEnum.Rentabilidad;

    public bool MostrarAgrupacion => ReporteSeleccionado == TipoReporteEnum.VentasPorPeriodo;

    public bool MostrarCajero => ReporteSeleccionado == TipoReporteEnum.VentasPorPeriodo;

    public bool MostrarCategoriaYMarca => ReporteSeleccionado is TipoReporteEnum.Ranking or TipoReporteEnum.Rentabilidad
        or TipoReporteEnum.StockCritico or TipoReporteEnum.SinMovimiento;

    public bool MostrarRankingFiltros => ReporteSeleccionado == TipoReporteEnum.Ranking;

    public bool MostrarAgruparPor => ReporteSeleccionado == TipoReporteEnum.Rentabilidad;

    public bool MostrarDias => ReporteSeleccionado == TipoReporteEnum.SinMovimiento;

    /// <summary>
    /// Algún filtro de los que muestra el reporte visible se apartó de su valor predeterminado: habilita "Limpiar filtros".
    /// </summary>
    public bool HayFiltrosActivos =>
        (MostrarFechas && PeriodoDistintoDelPredeterminado()) ||
        (MostrarAgrupacion && Agrupacion != AgrupacionTemporalEnum.Dia) ||
        (MostrarCajero && CajeroSeleccionado?.Id is not null) ||
        (MostrarCategoriaYMarca && (CategoriaSeleccionada?.Id is not null || MarcaSeleccionada?.Id is not null)) ||
        (MostrarRankingFiltros && (Criterio != CriterioRankingEnum.Unidades || Cantidad != CantidadPredeterminada)) ||
        (MostrarAgruparPor && AgrupacionRentabilidad != AgrupacionRentabilidadEnum.Categoria) ||
        (MostrarDias && Dias != DiasPredeterminados);

    // ---------------------------------------------------------------- Estado de la pantalla

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportarExcelCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    [NotifyPropertyChangedFor(nameof(PuedeExportarAhora))]
    private bool _estaCargando;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportarExcelCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    [NotifyPropertyChangedFor(nameof(PuedeExportarAhora))]
    private bool _estaExportando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>Resultado del reporte visible, o <c>null</c> si todavía no se consultó.</summary>
    [ObservableProperty]
    private ResultadoReporteDto? _resultadoActual;

    /// <summary>El reporte visible se consultó y no tiene filas (D-25). El tablero nunca se considera vacío.</summary>
    [ObservableProperty]
    private bool _estaVacio;

    [ObservableProperty]
    private string _mensajeVacio = string.Empty;

    /// <summary>El reporte visible todavía no tiene resultado (se está consultando por primera vez o cambió un filtro).</summary>
    [ObservableProperty]
    private bool _sinConsultar = true;

    [ObservableProperty]
    private bool _mostrarTablero;

    [ObservableProperty]
    private bool _mostrarVentasPorPeriodo;

    [ObservableProperty]
    private bool _mostrarRanking;

    [ObservableProperty]
    private bool _mostrarRentabilidad;

    [ObservableProperty]
    private bool _mostrarStockCritico;

    [ObservableProperty]
    private bool _mostrarSinMovimiento;

    /// <summary>Hay un gráfico al lado de la grilla: solo rentabilidad (ventas por período, D-34, y ranking, D-33, son tablas).</summary>
    [ObservableProperty]
    private bool _mostrarGraficoReporte;

    /// <summary>Se puede exportar el reporte visible: tiene resultado y no está vacío (D-25).</summary>
    public bool PuedeExportarResultado => ResultadoActual is not null && !EstaVacio;

    /// <summary>El botón "Exportar" del encabezado se habilita: hay datos y no hay una consulta ni otra exportación en curso.</summary>
    public bool PuedeExportarAhora => PuedeExportarPdf();

    public string? TooltipExportar => (MostrarMonotributo ? PuedeExportarMonitor() : PuedeExportarResultado)
        ? null
        : "No hay datos para exportar";

    // ---------------------------------------------------------------- Tablero

    [ObservableProperty]
    private string _totalVendidoTexto = string.Empty;

    [ObservableProperty]
    private VariacionIndicador _totalVendidoVariacion = FormatoReporte.Variacion(null);

    [ObservableProperty]
    private string _cantidadVentasTexto = string.Empty;

    [ObservableProperty]
    private VariacionIndicador _cantidadVentasVariacion = FormatoReporte.Variacion(null);

    [ObservableProperty]
    private string _margenBrutoTexto = string.Empty;


    [ObservableProperty]
    private VariacionIndicador _margenBrutoVariacion = FormatoReporte.Variacion(null);

    /// <summary>Lo que dejaron los servicios (fotocopias, anillados): su costo no es calculable, así que se ve el ingreso y no el margen.</summary>
    [ObservableProperty]
    private string _ingresosServiciosTexto = string.Empty;

    [ObservableProperty]
    private VariacionIndicador _ingresosServiciosVariacion = FormatoReporte.Variacion(null);

    /// <summary>Gastos del negocio del período (luz, alquiler, insumos), con factura o remito (G-9).</summary>
    [ObservableProperty]
    private string _gastosTexto = string.Empty;

    [ObservableProperty]
    private VariacionIndicador _gastosVariacion = FormatoReporte.Variacion(null);

    /// <summary>Margen de productos más servicios menos gastos: lo que dejó el negocio en el período (G-9).</summary>
    [ObservableProperty]
    private string _resultadoTexto = string.Empty;

    [ObservableProperty]
    private VariacionIndicador _resultadoVariacion = FormatoReporte.Variacion(null);

    /// <summary>Aclaración del resultado cuando incluye ajustes de cuenta corriente (RF-39), o <c>null</c> si no hubo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayAjustesCuentaCorriente))]
    private string? _ajustesCuentaCorrienteTexto;

    public bool HayAjustesCuentaCorriente => AjustesCuentaCorrienteTexto is not null;

    [ObservableProperty]
    private string _valorizacionTexto = string.Empty;

    [ObservableProperty]
    private string _bajoMinimoTexto = string.Empty;

    [ObservableProperty]
    private bool _hayBajoMinimo;

    /// <summary>Contra qué fechas se comparan las tarjetas del tablero (D-31).</summary>
    [ObservableProperty]
    private string _textoComparacion = string.Empty;

    // ---------------------------------------------------------------- Gráficos

    [ObservableProperty]
    private GraficoPantalla _graficoEvolucion = GraficoPantalla.Vacio;

    [ObservableProperty]
    private GraficoPantalla _graficoMargenCategoria = GraficoPantalla.Vacio;

    [ObservableProperty]
    private string _tituloMargenCategoria = "Margen bruto por categoría";

    /// <summary>Gráfico del reporte visible cuando no es el tablero.</summary>
    [ObservableProperty]
    private GraficoPantalla _graficoReporte = GraficoPantalla.Vacio;

    [ObservableProperty]
    private string _tituloGraficoReporte = string.Empty;

    // ---------------------------------------------------------------- Grillas y totales al pie

    [ObservableProperty]
    private IReadOnlyList<PuntoVentasDto> _filasVentasPorPeriodo = [];

    [ObservableProperty]
    private IReadOnlyList<RankingArticuloDto> _masVendidos = [];

    [ObservableProperty]
    private IReadOnlyList<RankingArticuloDto> _menosVendidos = [];

    [ObservableProperty]
    private IReadOnlyList<RentabilidadFilaDto> _filasRentabilidad = [];

    [ObservableProperty]
    private IReadOnlyList<StockCriticoFilaDto> _filasStockCritico = [];

    [ObservableProperty]
    private IReadOnlyList<ArticuloSinMovimientoDto> _filasSinMovimiento = [];

    /// <summary>
    /// Totales de Ventas por período y fila Total de Rentabilidad: la vista los muestra en una fila alineada bajo las
    /// columnas de su grilla, con el mismo formato que las celdas.
    /// </summary>
    [ObservableProperty]
    private VentasPorPeriodoDto? _totalesVentas;

    [ObservableProperty]
    private RentabilidadFilaDto? _totalRentabilidad;

    /// <summary>Ingreso de los servicios del reporte de Rentabilidad, que no entran en la grilla porque no tienen margen.</summary>
    [ObservableProperty]
    private string _ingresoServiciosRentabilidadTexto = string.Empty;

    [ObservableProperty]
    private bool _hayIngresoServiciosRentabilidad;

    /// <summary>Totales del reporte visible en una franja al pie (stock crítico y sin movimiento).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneResumen))]
    private IReadOnlyList<DatoResumen> _resumen = [];

    public bool TieneResumen => Resumen.Count > 0;

    // ---------------------------------------------------------------- Aviso del monotributo (IU-11, MM-19)

    /// <summary>Hay que mostrar la franja del tablero: el nivel es Atención o peor, o la escala está desactualizada.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarFranjaMonotributo))]
    private bool _mostrarAvisoMonotributo;

    /// <summary>
    /// La franja se ve en los reportes con aviso; con el monitor a la vista se oculta, porque el panel ya muestra el nivel
    /// (MM-19, modificada por MM-25).
    /// </summary>
    public bool MostrarFranjaMonotributo => MostrarAvisoMonotributo && !MostrarMonotributo;

    [ObservableProperty]
    private string _textoAvisoMonotributo = string.Empty;

    [ObservableProperty]
    private SeveridadAvisoEnum _severidadAvisoMonotributo = SeveridadAvisoEnum.Advertencia;

    /// <summary>Cambia a la opción Monotributo del selector desde el botón "Ver monitor" de la franja.</summary>
    [RelayCommand]
    public void VerMonitorMonotributo() => ReporteSeleccionado = TipoReporteEnum.Monotributo;

    /// <summary>
    /// Espera la consulta del aviso del monotributo, que corre aparte de la carga del tablero. Las pruebas la usan; la
    /// pantalla no.
    /// </summary>
    public Task EsperarAvisoMonotributoAsync() => _consultaAvisoMonotributo;

    /// <summary>
    /// Consulta el nivel del monitor sin demorar ni romper el tablero: se encola DESPUÉS de la consulta del tablero (las
    /// dos comparten el DbContext de la pantalla), y un fallo solo se registra en el log y deja la franja oculta. El
    /// servicio devuelve "no aplica" si el emisor no es Monotributo, así que ahí la franja no aparece.
    /// </summary>
    private async Task ConsultarAvisoMonotributoAsync()
    {
        if (_monitorMonotributo is null)
        {
            return;
        }

        var idActor = IdActor;

        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _monitorMonotributo.ObtenerSituacionAsync(idActor, token), token),
            PresentarAvisoMonotributo,
            ex => _logger.LogWarning(ex, "No se pudo consultar el monitor del monotributo para el tablero: {Mensaje}", ex.Message));
    }

    private void OcultarOpcionMonotributoSiNoAplica()
    {
        OnPropertyChanged(nameof(MostrarOpcionMonotributo));

        if (_emisorSinMonotributo && ReporteSeleccionado == TipoReporteEnum.Monotributo)
        {
            ReporteSeleccionado = TipoReporteEnum.Tablero;
        }
    }

    /// <summary>Un cambio del monitor que altera lo exportable (cargando, exportando) se refleja en el menú Exportar.</summary>
    private void AlCambiarElMonitor(object? remitente, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MonitorMonotributoViewModel.EstaCargando)
            or nameof(MonitorMonotributoViewModel.EstaExportando)
            or nameof(MonitorMonotributoViewModel.TieneSituacion))
        {
            NotificarExportacion();
        }

        // El encabezado del Tablero gira también mientras el monitor consulta
        if (e.PropertyName == nameof(MonitorMonotributoViewModel.EstaCargando) && Monotributo is not null)
        {
            EstaCargando = Monotributo.EstaCargando || _carga.EnCurso;
        }
    }

    private void PresentarAvisoMonotributo(SituacionMonotributoDto situacion)
    {
        // Un emisor que no es Monotributo no tiene monitor: la opción del selector se oculta (MM-25).
        _emisorSinMonotributo = !situacion.Aplica;
        OcultarOpcionMonotributoSiNoAplica();

        var requiereAtencion = situacion is { Aplica: true, HayEscala: true }
            && (situacion.Nivel >= NivelAlertaMonotributoEnum.Atencion || situacion.EscalaDesactualizada);

        if (!requiereAtencion)
        {
            MostrarAvisoMonotributo = false;
            TextoAvisoMonotributo = string.Empty;
            return;
        }

        if (situacion.Nivel >= NivelAlertaMonotributoEnum.Atencion)
        {
            TextoAvisoMonotributo = $"Monotributo: {TextosMonotributo.TituloNivel(situacion.Nivel)}. {TextosMonotributo.ExplicacionNivel(situacion.Nivel)}";
            SeveridadAvisoMonotributo = PresentacionMonotributo.Severidad(situacion.Nivel);
        }
        else
        {
            TextoAvisoMonotributo = $"Monotributo: la escala cargada rige desde hace {situacion.MesesDeAntiguedadEscala} meses. Verificá los valores en ARCA.";
            SeveridadAvisoMonotributo = SeveridadAvisoEnum.Advertencia;
        }

        MostrarAvisoMonotributo = true;
    }

    // ---------------------------------------------------------------- Consulta

    private DateOnly Hoy => DateOnly.FromDateTime(_reloj.GetLocalNow().DateTime);

    private int IdActor => _session.IdUsuario ?? 0;

    /// <summary>
    /// Carga las listas de los combos una sola vez y consulta el tablero del mes en curso. Si ya hay un tablero
    /// consultado (se volvió a mostrar la misma pantalla), no hace nada.
    /// </summary>
    [RelayCommand]
    public async Task CargarAsync()
    {
        if (_resultados.ContainsKey(TipoReporteEnum.Tablero) && _listasCargadas)
        {
            return;
        }

        EstaCargando = true;
        MensajeError = null;

        if (!_listasCargadas)
        {
            await CargarListasAsync();
        }

        // Antes del tablero: el calendario y la consulta necesitan conocer el límite inferior (D-32).
        await CargarFechaMinimaAsync();
        await ConsultarReporteAsync(TipoReporteEnum.Tablero);

        // Aparte del tablero: no se espera, así que no demora su carga (MM-19).
        _consultaAvisoMonotributo = ConsultarAvisoMonotributoAsync();
    }

    /// <summary>
    /// Abre el reporte de stock crítico desde el aviso "N bajo mínimo" del tablero: es el único indicador accionable y
    /// lleva al detalle de qué reponer. Reutiliza el cambio de pestaña, que consulta el reporte si todavía no lo hizo.
    /// </summary>
    [RelayCommand]
    public void VerStockCritico()
    {
        ReporteSeleccionado = TipoReporteEnum.StockCritico;
    }

    /// <summary>
    /// Vuelve todos los filtros a lo predeterminado (período del mes en curso, "Todas", "Todos", los valores iniciales de
    /// cada combo) y consulta una sola vez el reporte visible.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HayFiltrosActivos))]
    public void LimpiarFiltros()
    {
        _restableciendo = true;
        try
        {
            var (desde, hasta) = RangoPredeterminado();
            FiltroPeriodo.EstablecerRango(desde, hasta);
            Agrupacion = AgrupacionTemporalEnum.Dia;
            AgrupacionRentabilidad = AgrupacionRentabilidadEnum.Categoria;
            Criterio = CriterioRankingEnum.Unidades;
            Cantidad = CantidadPredeterminada;
            Dias = DiasPredeterminados;
            CategoriaSeleccionada = Categorias[0];
            MarcaSeleccionada = Marcas[0];
            CajeroSeleccionado = Cajeros[0];
        }
        finally
        {
            _restableciendo = false;
        }

        AlCambiarFiltro();
    }

    /// <summary>
    /// Espera la consulta que se disparó sola al cambiar de reporte o de filtro. Las pruebas y quien necesite saber cuándo
    /// terminó la usan; el enlace de la pantalla no.
    /// </summary>
    public Task EsperarConsultaAutomaticaAsync() => _consultaAutomatica;

    public void Dispose()
    {
        Monotributo?.Dispose();
        _carga.Dispose();
        GC.SuppressFinalize(this);
    }

    partial void OnReporteSeleccionadoChanged(TipoReporteEnum value)
    {
        MensajeError = null;
        ActualizarPresentacion();

        // El monitor no consulta IReporteService: lo carga (o actualiza) su ViewModel, en la misma fila de accesos a datos.
        // No espera a la carga inicial: el monitor es independiente de los combos y del tablero.
        if (value == TipoReporteEnum.Monotributo)
        {
            _consultaAutomatica = Monotributo is null ? Task.CompletedTask : Monotributo.ActualizarAsync();
            return;
        }

        // Una pestaña que nunca se consultó se consulta sola la primera vez; una ya consultada muestra su último resultado.
        // Antes de la carga inicial no se consulta: CargarAsync ya consulta el tablero.
        if (_listasCargadas)
        {
            _consultaAutomatica = ConsultarSiHaceFaltaAsync(value);
        }
    }

    partial void OnCategoriaSeleccionadaChanged(OpcionFiltro? value)
    {
        OnPropertyChanged(nameof(IdCategoria));
        AlCambiarFiltro();
    }

    partial void OnMarcaSeleccionadaChanged(OpcionFiltro? value)
    {
        OnPropertyChanged(nameof(IdMarca));
        AlCambiarFiltro();
    }

    partial void OnCajeroSeleccionadoChanged(OpcionFiltro? value)
    {
        OnPropertyChanged(nameof(IdUsuario));
        AlCambiarFiltro();
    }

    partial void OnAgrupacionChanged(AgrupacionTemporalEnum value) => AlCambiarFiltro();

    partial void OnAgrupacionRentabilidadChanged(AgrupacionRentabilidadEnum value) => AlCambiarFiltro();

    partial void OnCriterioChanged(CriterioRankingEnum value) => AlCambiarFiltro();

    partial void OnCantidadChanged(int value) => AlCambiarFiltro();

    partial void OnDiasChanged(int value) => AlCambiarFiltro();

    /// <summary>
    /// Un filtro cambió: los resultados guardados de los demás reportes ya no corresponden a los filtros y se descartan (se
    /// consultan al volver a ellos); el visible se consulta ahora y conserva su resultado anterior en pantalla hasta que
    /// llega el nuevo. No consulta antes de la carga inicial ni mientras "Limpiar filtros" cambia varios filtros a la vez.
    /// </summary>
    private void AlCambiarFiltro()
    {
        OnPropertyChanged(nameof(HayFiltrosActivos));
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Desde));
        OnPropertyChanged(nameof(Hasta));

        if (!_listasCargadas || _restableciendo)
        {
            return;
        }

        var visible = ReporteSeleccionado;
        foreach (var tipo in _resultados.Keys.Where(t => t != visible).ToList())
        {
            _resultados.Remove(tipo);
        }

        // El monitor no tiene filtros ni resultado guardado: no hay nada que consultar.
        if (visible == TipoReporteEnum.Monotributo)
        {
            return;
        }

        _consultaAutomatica = ConsultarReporteAsync(visible);
    }

    // Desde el día 1 del mes en curso (o la primera venta, si es posterior) hasta hoy
    private (DateTime Desde, DateTime Hasta) RangoPredeterminado()
    {
        var hoy = Hoy;
        var desde = FiltroPeriodo.Acotar(new DateTime(hoy.Year, hoy.Month, 1));

        return (desde, hoy.ToDateTime(TimeOnly.MinValue));
    }

    private bool PeriodoDistintoDelPredeterminado()
    {
        var (desde, hasta) = RangoPredeterminado();

        return FiltroPeriodo.DesdeAplicado != desde || FiltroPeriodo.HastaAplicado != hasta;
    }

    private async Task CargarFechaMinimaAsync()
    {
        var idActor = IdActor;

        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _reporteService.ObtenerFechaMinimaAsync(idActor, token), token),
            minima =>
            {
                var fechaMinima = minima.ToDateTime(TimeOnly.MinValue);

                // Un Desde por defecto (día 1 del mes) anterior a la primera venta se corre a ella; si no, la primera
                // consulta del tablero sería rechazada. Sin avisar: CargarAsync consulta a continuación.
                if (FiltroPeriodo.DesdeAplicado is { } desde && desde < fechaMinima)
                {
                    FiltroPeriodo.EstablecerRango(fechaMinima, FiltroPeriodo.HastaAplicado);
                }

                FiltroPeriodo.FechaMinima = fechaMinima;
            },
            InformarError);
    }

    private async Task CargarListasAsync()
    {
        var idActor = IdActor;

        await _carga.EjecutarOperacionAsync(
            token => Task.Run(
                async () =>
                {
                    // Secuencial a propósito: las tres consultas comparten el DbContext de la pantalla.
                    var categorias = await _inventarioService.ListarCategoriasAsync(token);
                    var marcas = await _inventarioService.ListarMarcasAsync(token);
                    var usuarios = await _usuarioService.ListarUsuariosAsync(idActor, token);
                    return (Categorias: categorias, Marcas: marcas, Usuarios: usuarios);
                },
                token),
            listas =>
            {
                Reemplazar(Categorias, TextoTodas, listas.Categorias.Select(c => new OpcionFiltro(c.IdCategoria, c.NombreCategoria)));
                Reemplazar(Marcas, TextoTodas, listas.Marcas.Select(m => new OpcionFiltro(m.IdMarca, m.NombreMarca)));

                // El Administrador no opera ventas: no es un cajero que se pueda filtrar.
                Reemplazar(
                    Cajeros,
                    TextoTodos,
                    listas.Usuarios.Where(u => u.Rol != RolUsuarioEnum.Administrador).Select(u => new OpcionFiltro(u.IdUsuario, u.NombreCompleto)));

                CategoriaSeleccionada = Categorias[0];
                MarcaSeleccionada = Marcas[0];
                CajeroSeleccionado = Cajeros[0];
                _listasCargadas = true;
            },
            InformarError);

        // Si las listas fallaron igual se sigue: los combos quedan con "Todas" y los reportes funcionan sin esos filtros.
        _listasCargadas = true;
    }

    private async Task ConsultarReporteAsync(TipoReporteEnum tipo)
    {
        MensajeError = null;

        Func<CancellationToken, Task<ResultadoReporteDto>> consulta;
        try
        {
            consulta = CrearConsulta(tipo);
        }
        catch (InvalidOperationException ex)
        {
            MensajeError = ex.Message;
            EstaCargando = _carga.EnCurso;
            return;
        }

        EstaCargando = true;

        await _carga.EjecutarAsync(
            token => Task.Run(() => consulta(token), token),
            resultado =>
            {
                _resultados[tipo] = resultado;

                // El resultado puede llegar con otro reporte a la vista: solo se redibuja lo que se está mirando.
                ActualizarPresentacion();
            },
            InformarError);

        // Con una consulta más nueva en curso (otro reporte, otro clic) la pantalla sigue ocupada.
        EstaCargando = _carga.EnCurso;
    }

    private async Task ConsultarSiHaceFaltaAsync(TipoReporteEnum tipo)
    {
        if (!_resultados.ContainsKey(tipo))
        {
            await ConsultarReporteAsync(tipo);
        }
    }

    /// <summary>
    /// Arma la llamada al servicio con una copia de los filtros de este momento: lo que el Gerente cambie mientras se
    /// consulta no altera la consulta en curso. Se ejecuta en el hilo de UI; la consulta corre luego fuera de él.
    /// </summary>
    private Func<CancellationToken, Task<ResultadoReporteDto>> CrearConsulta(TipoReporteEnum tipo)
    {
        var idActor = IdActor;

        switch (tipo)
        {
            case TipoReporteEnum.Tablero:
                {
                    var (desde, hasta) = LeerPeriodo();
                    var filtro = new FiltroPeriodoDto { Desde = desde, Hasta = hasta };
                    return async token => await _reporteService.ObtenerTableroAsync(idActor, filtro, token);
                }

            case TipoReporteEnum.VentasPorPeriodo:
                {
                    var (desde, hasta) = LeerPeriodo();
                    var filtro = new FiltroVentasPorPeriodoDto
                    {
                        Desde = desde,
                        Hasta = hasta,
                        Agrupacion = Agrupacion,
                        IdUsuario = IdUsuario
                    };
                    return async token => await _reporteService.ObtenerVentasPorPeriodoAsync(idActor, filtro, token);
                }

            case TipoReporteEnum.Ranking:
                {
                    var (desde, hasta) = LeerPeriodo();
                    var filtro = new FiltroRankingDto
                    {
                        Desde = desde,
                        Hasta = hasta,
                        IdCategoria = IdCategoria,
                        IdMarca = IdMarca,
                        Criterio = Criterio,
                        Cantidad = Cantidad
                    };
                    return async token => await _reporteService.ObtenerRankingAsync(idActor, filtro, token);
                }

            case TipoReporteEnum.Rentabilidad:
                {
                    var (desde, hasta) = LeerPeriodo();
                    var filtro = new FiltroRentabilidadDto
                    {
                        Desde = desde,
                        Hasta = hasta,
                        IdCategoria = IdCategoria,
                        IdMarca = IdMarca,
                        AgruparPor = AgrupacionRentabilidad
                    };
                    return async token => await _reporteService.ObtenerRentabilidadAsync(idActor, filtro, token);
                }

            case TipoReporteEnum.StockCritico:
                {
                    var filtro = new FiltroInventarioDto { IdCategoria = IdCategoria, IdMarca = IdMarca };
                    return async token => await _reporteService.ObtenerStockCriticoAsync(idActor, filtro, token);
                }

            case TipoReporteEnum.SinMovimiento:
                {
                    var filtro = new FiltroSinMovimientoDto { IdCategoria = IdCategoria, IdMarca = IdMarca, Dias = Dias };
                    return async token => await _reporteService.ObtenerSinMovimientoAsync(idActor, filtro, token);
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Reporte no soportado.");
        }
    }

    private (DateOnly Desde, DateOnly Hasta) LeerPeriodo()
    {
        if (FiltroPeriodo.DesdeAplicado is not { } desde || FiltroPeriodo.HastaAplicado is not { } hasta)
        {
            throw new InvalidOperationException("Indique las fechas Desde y Hasta del período.");
        }

        return (DateOnly.FromDateTime(desde), DateOnly.FromDateTime(hasta));
    }

    // ---------------------------------------------------------------- Exportación

    [RelayCommand(CanExecute = nameof(PuedeExportarExcel))]
    public Task ExportarExcelAsync() => ExportarAsync(FormatoExportacionEnum.Excel);

    /// <summary>
    /// Con el monitor del monotributo a la vista, el PDF es el del monitor: su ViewModel ya pide la ruta, genera el
    /// documento y muestra el resultado (MM-20, MM-25).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeExportarPdf))]
    public Task ExportarPdfAsync()
    {
        return MostrarMonotributo && Monotributo is not null
            ? Monotributo.ExportarPdfAsync()
            : ExportarAsync(FormatoExportacionEnum.Pdf);
    }

    private bool PuedeExportar() => PuedeExportarResultado && !EstaCargando && !EstaExportando;

    // El monitor solo se exporta a PDF (MM-20): con él a la vista, Excel queda deshabilitado.
    private bool PuedeExportarExcel() => !MostrarMonotributo && PuedeExportar();

    private bool PuedeExportarPdf() => MostrarMonotributo ? PuedeExportarMonitor() : PuedeExportar();

    private bool PuedeExportarMonitor() =>
        Monotributo is not null && !EstaExportando && Monotributo.ExportarPdfCommand.CanExecute(null);

    /// <summary>Explica por qué "Excel" está deshabilitado con el monitor a la vista; <c>null</c> en los demás reportes.</summary>
    public string? TooltipExcel => MostrarMonotributo ? "El monitor del monotributo se exporta solo a PDF" : null;

    private void NotificarExportacion()
    {
        OnPropertyChanged(nameof(PuedeExportarAhora));
        OnPropertyChanged(nameof(TooltipExportar));
        OnPropertyChanged(nameof(TooltipExcel));
        ExportarExcelCommand.NotifyCanExecuteChanged();
        ExportarPdfCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Exporta el último resultado consultado del reporte visible, que es lo que el Gerente está viendo. Si cambió los
    /// filtros pero no volvió a consultar, el archivo conserva los filtros del resultado y no los nuevos: lo exportado
    /// siempre coincide con la pantalla (RF-26). Un fallo de escritura se reintenta con el MISMO resultado, sin consultar
    /// la base otra vez.
    /// </summary>
    private async Task ExportarAsync(FormatoExportacionEnum formato)
    {
        var resultado = ResultadoActual;
        if (resultado is null || EstaVacio)
        {
            return;
        }

        var ruta = _dialogService.ElegirArchivoDestino(NombreSugerido(ReporteSeleccionado, resultado), formato);
        if (ruta is null)
        {
            return;
        }

        var idActor = IdActor;
        EstaExportando = true;
        MensajeError = null;

        try
        {
            while (true)
            {
                var archivoAbierto = false;

                try
                {
                    // Ley 4: crear el archivo y escribirlo no corre en el hilo de UI; la generación del documento ya corre fuera de él.
                    await using var destino = await Task.Run(() => _dialogService.AbrirArchivoDestino(ruta));
                    archivoAbierto = true;
                    await _exportacionService.ExportarAsync(idActor, resultado, formato, destino);

                    _dialogService.MostrarExito($"Reporte guardado en {ruta}");
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(ex, "No se pudo guardar el reporte en {Ruta}: {Mensaje}", ruta, ex.Message);
                    BorrarArchivoParcial(ruta, archivoAbierto);

                    var reintentar = _dialogService.ConfirmarReintento(
                        $"No se pudo guardar el archivo: {ex.Message}. Cerralo si está abierto en otra aplicación. ¿Reintentar?");
                    if (!reintentar)
                    {
                        return;
                    }
                }
                catch (Exception ex)
                {
                    BorrarArchivoParcial(ruta, archivoAbierto);
                    InformarError(ex);
                    return;
                }
            }
        }
        finally
        {
            EstaExportando = false;
        }
    }

    /// <summary>
    /// Si el fallo ocurrió DESPUÉS de abrir el archivo (al generar o al escribir), queda un archivo a medias: se borra
    /// antes de ofrecer el reintento. <c>FileMode.Create</c> ya lo había truncado, así que no se pierde nada que no se
    /// hubiera perdido. Si falló al ABRIRLO (por ejemplo, está abierto en Excel), el archivo existente no es nuestro y no
    /// se toca.
    /// </summary>
    private void BorrarArchivoParcial(string ruta, bool archivoAbierto)
    {
        if (archivoAbierto)
        {
            _dialogService.EliminarArchivoParcial(ruta);
        }
    }

    private string NombreSugerido(TipoReporteEnum tipo, ResultadoReporteDto resultado)
    {
        // Las fechas salen del resultado y no de los filtros de la pantalla, que pudieron cambiar después de consultar.
        FiltroPeriodoDto? periodo = resultado switch
        {
            TableroDto r => r.Filtro,
            VentasPorPeriodoDto r => r.Filtro,
            RankingArticulosDto r => r.Filtro,
            RentabilidadDto r => r.Filtro,
            _ => null
        };

        return periodo is null
            ? $"Reporte-{tipo}-{Hoy:yyyyMMdd}"
            : $"Reporte-{tipo}-{periodo.Desde:yyyyMMdd}-{periodo.Hasta:yyyyMMdd}";
    }

    // ---------------------------------------------------------------- Errores

    private void InformarError(Exception ex)
    {
        switch (ex)
        {
            case ValidationException validacion:
                MensajeError = validacion.Errors.Any()
                    ? string.Join("\n", validacion.Errors.Select(e => e.ErrorMessage).Distinct())
                    : validacion.Message;
                break;

            case OperacionNoAutorizadaException:
                MensajeError = ex.Message;
                break;

            default:
                _logger.LogError(ex, "Error en el tablero gerencial: {Mensaje}", ex.Message);
                MensajeError = MensajeErrorInesperado;
                break;
        }
    }

    // ---------------------------------------------------------------- Presentación

    /// <summary>
    /// Vuelca el último resultado del reporte visible en las propiedades que enlaza la vista (tarjetas, gráficos,
    /// grillas y totales). Sin resultado, deja todo vacío.
    /// </summary>
    private void ActualizarPresentacion()
    {
        var tipo = ReporteSeleccionado;
        var resultado = _resultados.GetValueOrDefault(tipo);

        ResultadoActual = resultado;
        SinConsultar = resultado is null;

        EstaVacio = resultado switch
        {
            VentasPorPeriodoDto r => r.Puntos.Count == 0,
            RankingArticulosDto r => r.MasVendidos.Count == 0 && r.MenosVendidos.Count == 0,
            RentabilidadDto r => r.Filas.Count == 0,
            StockCriticoDto r => r.Filas.Count == 0,
            SinMovimientoDto r => r.Filas.Count == 0,
            _ => false
        };

        MensajeVacio = tipo switch
        {
            TipoReporteEnum.StockCritico => "No hay artículos bajo el stock mínimo con los filtros elegidos",
            TipoReporteEnum.SinMovimiento => "No hay artículos sin movimiento con los filtros elegidos",
            _ => "No hay datos para el período elegido"
        };

        var conDatos = resultado is not null && !EstaVacio;
        MostrarTablero = tipo == TipoReporteEnum.Tablero && resultado is not null;
        MostrarVentasPorPeriodo = tipo == TipoReporteEnum.VentasPorPeriodo && conDatos;
        MostrarRanking = tipo == TipoReporteEnum.Ranking && conDatos;
        MostrarRentabilidad = tipo == TipoReporteEnum.Rentabilidad && conDatos;
        MostrarStockCritico = tipo == TipoReporteEnum.StockCritico && conDatos;
        MostrarSinMovimiento = tipo == TipoReporteEnum.SinMovimiento && conDatos;
        MostrarGraficoReporte = MostrarRentabilidad;

        PresentarTablero(resultado as TableroDto);
        FilasVentasPorPeriodo = (resultado as VentasPorPeriodoDto)?.Puntos ?? [];
        MasVendidos = (resultado as RankingArticulosDto)?.MasVendidos ?? [];
        MenosVendidos = (resultado as RankingArticulosDto)?.MenosVendidos ?? [];
        FilasRentabilidad = (resultado as RentabilidadDto)?.Filas ?? [];
        TotalesVentas = resultado as VentasPorPeriodoDto;
        TotalRentabilidad = (resultado as RentabilidadDto)?.Total;
        var rentabilidadServicios = resultado as RentabilidadDto;
        HayIngresoServiciosRentabilidad = rentabilidadServicios is { Servicios.Count: > 0 };
        IngresoServiciosRentabilidadTexto = rentabilidadServicios is null
            ? string.Empty
            : FormatoReporte.Moneda(rentabilidadServicios.IngresoServicios);
        FilasStockCritico = (resultado as StockCriticoDto)?.Filas ?? [];
        FilasSinMovimiento = (resultado as SinMovimientoDto)?.Filas ?? [];

        // Gráfico, título y totales del reporte visible: siempre salen de SU resultado guardado y se asignan de una vez
        // (sin pasar por un gráfico vacío), también al volver a una pestaña ya consultada.
        var (grafico, titulo, resumen) = ConstruirGraficoYResumen(resultado);
        GraficoReporte = grafico;
        TituloGraficoReporte = titulo;
        Resumen = resumen;

        OnPropertyChanged(nameof(PuedeExportarResultado));
        NotificarExportacion();
    }

    private void PresentarTablero(TableroDto? tablero)
    {
        if (tablero is null)
        {
            GraficoEvolucion = GraficoPantalla.Vacio;
            GraficoMargenCategoria = GraficoPantalla.Vacio;
            return;
        }

        // Los indicadores van redondeados a pesos; los reportes de detalle y la exportación conservan los centavos.
        TotalVendidoTexto = FormatoReporte.MonedaSinCentavos(tablero.TotalVendido.Valor);
        TotalVendidoVariacion = FormatoReporte.Variacion(tablero.TotalVendido.VariacionPorcentual);

        CantidadVentasTexto = FormatoReporte.Entero((long)tablero.CantidadVentas.Valor);
        CantidadVentasVariacion = FormatoReporte.Variacion(tablero.CantidadVentas.VariacionPorcentual);

        MargenBrutoTexto = FormatoReporte.MonedaSinCentavos(tablero.MargenBruto.Valor);
        MargenBrutoVariacion = FormatoReporte.Variacion(tablero.MargenBruto.VariacionPorcentual);

        IngresosServiciosTexto = FormatoReporte.MonedaSinCentavos(tablero.IngresosServicios.Valor);
        IngresosServiciosVariacion = FormatoReporte.Variacion(tablero.IngresosServicios.VariacionPorcentual);

        GastosTexto = FormatoReporte.MonedaSinCentavos(tablero.Gastos.Valor);
        GastosVariacion = FormatoReporte.Variacion(tablero.Gastos.VariacionPorcentual);

        ResultadoTexto = FormatoReporte.MonedaSinCentavos(tablero.ResultadoDelPeriodo.Valor);
        AjustesCuentaCorrienteTexto = tablero.AjustesCuentaCorriente.Valor == 0m
            ? null
            : $"Incluye {FormatoReporte.MonedaSinCentavos(tablero.AjustesCuentaCorriente.Valor)} de ajustes de cta. cte.";
        ResultadoVariacion = FormatoReporte.Variacion(tablero.ResultadoDelPeriodo.VariacionPorcentual);

        var desdeAnterior = tablero.DesdeAnterior.ToString("dd/MM/yyyy", FormatoReporte.Cultura);
        var hastaAnterior = tablero.HastaAnterior.ToString("dd/MM/yyyy", FormatoReporte.Cultura);
        TextoComparacion = $"Comparado con el período del {desdeAnterior} al {hastaAnterior}";

        ValorizacionTexto = FormatoReporte.MonedaSinCentavos(tablero.ValorizacionInventarioCosto);
        BajoMinimoTexto = $"{FormatoReporte.Entero(tablero.ArticulosBajoStockMinimo)} bajo mínimo";
        HayBajoMinimo = tablero.ArticulosBajoStockMinimo > 0;

        GraficoEvolucion = ConstructorGraficos.Lineas(
            "Total vendido",
            tablero.EvolucionVentas.Select(p => FormatoReporte.EtiquetaPeriodo(p.InicioPeriodo, tablero.AgrupacionEvolucion)).ToList(),
            tablero.EvolucionVentas.Select(p => p.TotalVendido).ToList(),
            ultimoPuntoParcial: tablero.Filtro.Hasta >= Hoy);

        GraficoMargenCategoria = ConstructorGraficos.BarrasHorizontales(
            "Margen bruto",
            tablero.MargenPorCategoria.Select(f => f.Grupo).ToList(),
            tablero.MargenPorCategoria.Select(f => f.MargenBruto).ToList(),
            ConstructorGraficos.MaximoBarrasTablero);
        TituloMargenCategoria = "Margen bruto por categoría"
            + SufijoPrimeros(tablero.MargenPorCategoria.Count, ConstructorGraficos.MaximoBarrasTablero);
    }

    /// <summary>
    /// Arma el gráfico del panel derecho, su título y la franja de totales para el resultado recibido. El tablero y los
    /// reportes sin gráfico (ventas por período, ranking, stock crítico y sin movimiento). Los totales de ventas y rentabilidad no van acá: tienen su propia fila alineada devuelven un gráfico vacío.
    /// </summary>
    private static (GraficoPantalla Grafico, string Titulo, IReadOnlyList<DatoResumen> Resumen) ConstruirGraficoYResumen(
        ResultadoReporteDto? resultado)
    {
        switch (resultado)
        {
            case RentabilidadDto rentabilidad:
                var agrupacion = rentabilidad.Filtro.AgruparPor;
                return (
                    ConstructorGraficos.BarrasHorizontales(
                        "Margen bruto",
                        rentabilidad.Filas.Select(f => f.Grupo).ToList(),
                        rentabilidad.Filas.Select(f => f.MargenBruto).ToList(),
                        ConstructorGraficos.MaximoBarrasReporte,
                        ConstructorGraficos.LargoEtiquetaReporte),
                    $"Margen bruto por {EnumATextoConverter.ATexto(agrupacion).ToLower(FormatoReporte.Cultura)}"
                        + SufijoPrimeros(rentabilidad.Filas.Count, ConstructorGraficos.MaximoBarrasReporte),
                    []);

            case StockCriticoDto stock:
                return (
                    GraficoPantalla.Vacio,
                    string.Empty,
                    [
                        new DatoResumen("Artículos considerados", FormatoReporte.Entero(stock.ArticulosConsiderados)),
                        new DatoResumen("Valorización a costo", FormatoReporte.Moneda(stock.ValorizacionCosto)),
                        new DatoResumen("Valorización a venta", FormatoReporte.Moneda(stock.ValorizacionVenta))
                    ]);

            case SinMovimientoDto sinMovimiento:
                return (
                    GraficoPantalla.Vacio,
                    string.Empty,
                    [
                        new DatoResumen("Capital inmovilizado", FormatoReporte.Moneda(sinMovimiento.CapitalInmovilizadoTotal)),
                        new DatoResumen("Sin ventas desde", sinMovimiento.SinVentasDesde.ToString("dd/MM/yyyy", FormatoReporte.Cultura))
                    ]);

            default:
                return (GraficoPantalla.Vacio, string.Empty, []);
        }
    }

    /// <summary>Sufijo del título cuando el gráfico muestra menos elementos que la grilla: " (primeros 8)".</summary>
    // "(top 5)": sin género gramatical, sirve igual para categorías, marcas y artículos.
    private static string SufijoPrimeros(int cantidad, int maximo)
    {
        return cantidad > maximo ? $" (top {maximo})" : string.Empty;
    }

    private static void Reemplazar(ObservableCollection<OpcionFiltro> destino, string textoTodas, IEnumerable<OpcionFiltro> opciones)
    {
        destino.Clear();
        destino.Add(new OpcionFiltro(null, textoTodas));
        foreach (var opcion in opciones)
        {
            destino.Add(opcion);
        }
    }
}
