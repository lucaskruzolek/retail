using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Retail.App.Services;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;

namespace Retail.App.ViewModels.Proveedores;

/// <summary>
/// ViewModel para el diálogo modal de importación de planillas de catálogos mayoristas en streaming (Etapa 2.2).
/// Encapsula la selección de archivo, configuración de columnas y feedback de progreso de MiniExcel.
/// </summary>
public partial class ImportarPlanillaViewModel : ObservableObject
{
    private readonly IProveedorService _proveedorService;
    private readonly IProveedorDialogService _dialogService;
    private readonly ILogger<ImportarPlanillaViewModel> _logger;

    [ObservableProperty]
    private ProveedorDto? _proveedor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayArchivoSeleccionado))]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    private string? _rutaArchivo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    private string _columnaCodigo = "CODIGO";

    [ObservableProperty]
    private string? _columnaCodigoBarras = "EAN";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    private string _columnaDescripcion = "DESCRIPCION";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    private string _columnaPrecio = "PRECIO";

    /// <summary>
    /// Columnas opcionales con la clasificación del proveedor (Track 6.6, M-12): sus valores alimentan las
    /// equivalencias del proveedor. Si la planilla no trae la columna, se importa sin ese dato.
    /// </summary>
    [ObservableProperty]
    private string? _columnaRubro = "RUBRO";

    [ObservableProperty]
    private string? _columnaCategoria = "CATEGORIA";

    [ObservableProperty]
    private string? _columnaMarca = "MARCA";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    private int _filaEncabezado = 1;

    /// <summary>
    /// Sugerir categoría y marca a cada ítem con las reglas de la tienda (Track 6.6, M-75). Arranca con la preferencia
    /// del proveedor; la clasificación misma la orquesta la página del explorador con el resultado (M-79).
    /// </summary>
    [ObservableProperty]
    private bool _clasificarCatalogo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    [NotifyPropertyChangedFor(nameof(PuedeEditarClasificacion))]
    private bool _isBusy;

    /// <summary>
    /// Verdadero cuando la importación terminó sin error ni cancelación. Separa el estado final
    /// del estado de progreso (<see cref="IsBusy"/>) y bloquea la reimportación del mismo archivo.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeImportar))]
    [NotifyPropertyChangedFor(nameof(PuedeEditarClasificacion))]
    [NotifyPropertyChangedFor(nameof(ImportacionConObservaciones))]
    [NotifyPropertyChangedFor(nameof(TextoBotonCerrar))]
    private bool _importacionCompletada;

    /// <summary>Resumen de la importación exitosa que se muestra en el aviso de confirmación.</summary>
    [ObservableProperty]
    private string? _mensajeExito;

    /// <summary>
    /// Filas leídas hasta el momento. Con lectura streaming no se conoce el total por adelantado,
    /// por eso la barra es indeterminada y el avance se informa como cantidad de filas (H-04).
    /// </summary>
    [ObservableProperty]
    private int _filasLeidas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeEstado))]
    private string? _mensajeEstado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeError))]
    private string? _mensajeError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneResultado))]
    [NotifyPropertyChangedFor(nameof(TieneErroresDetalle))]
    [NotifyCanExecuteChangedFor(nameof(VerDetalleCommand))]
    [NotifyPropertyChangedFor(nameof(ImportacionConObservaciones))]
    private ResultadoImportacionDto? _ultimoResultado;

    public bool HayArchivoSeleccionado => !string.IsNullOrWhiteSpace(RutaArchivo);
    public bool TieneMensajeEstado => !string.IsNullOrWhiteSpace(MensajeEstado);
    public bool TieneMensajeError => !string.IsNullOrWhiteSpace(MensajeError);
    public bool TieneResultado => UltimoResultado != null;

    /// <summary>Importación terminada pero con filas omitidas por error (variante de advertencia del aviso).</summary>
    public bool ImportacionConObservaciones => ImportacionCompletada && UltimoResultado is { FilasConError: > 0 };

    /// <summary>La preferencia de clasificar no cambia mientras se importa ni después de importar.</summary>
    public bool PuedeEditarClasificacion => !IsBusy && !ImportacionCompletada;

    public string TextoBotonCerrar => ImportacionCompletada ? "Cerrar y ver catálogo" : "Cerrar";

    /// <summary>Indica si hay filas con error para mostrar su detalle en el diálogo (H-01).</summary>
    public bool TieneErroresDetalle => UltimoResultado is { ErroresDetalle.Count: > 0 };

    public bool PuedeImportar =>
        !IsBusy &&
        !ImportacionCompletada &&
        Proveedor != null &&
        HayArchivoSeleccionado &&
        FilaEncabezado >= 1 &&
        !string.IsNullOrWhiteSpace(ColumnaCodigo) &&
        !string.IsNullOrWhiteSpace(ColumnaDescripcion) &&
        !string.IsNullOrWhiteSpace(ColumnaPrecio);

    public bool DialogResult { get; private set; }

    public ImportarPlanillaViewModel(
        IProveedorService proveedorService,
        IProveedorDialogService dialogService,
        ILogger<ImportarPlanillaViewModel> logger)
    {
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Al elegir otro archivo se descarta el resultado anterior y se habilita una nueva importación.</summary>
    partial void OnRutaArchivoChanged(string? value)
    {
        UltimoResultado = null;
        ImportacionCompletada = false;
        MensajeExito = null;
        MensajeError = null;
        MensajeEstado = null;
    }

    public void Inicializar(ProveedorDto proveedor)
    {
        Proveedor = proveedor ?? throw new ArgumentNullException(nameof(proveedor));
        RutaArchivo = null;
        // Un proveedor con formato recordado (FP-3) arranca con sus columnas; una columna opcional ausente queda
        // vacía. Sin formato, los valores por defecto.
        if (proveedor.FormatoPlanilla is { } formato)
        {
            ColumnaCodigo = formato.ColumnaCodigo;
            ColumnaCodigoBarras = formato.ColumnaCodigoBarras;
            ColumnaDescripcion = formato.ColumnaDescripcion;
            ColumnaPrecio = formato.ColumnaPrecioCosto;
            ColumnaRubro = formato.ColumnaRubro;
            ColumnaCategoria = formato.ColumnaCategoria;
            ColumnaMarca = formato.ColumnaMarca;
            FilaEncabezado = formato.FilaEncabezado;
        }
        else
        {
            ColumnaCodigo = "CODIGO";
            ColumnaCodigoBarras = "EAN";
            ColumnaDescripcion = "DESCRIPCION";
            ColumnaPrecio = "PRECIO";
            ColumnaRubro = "RUBRO";
            ColumnaCategoria = "CATEGORIA";
            ColumnaMarca = "MARCA";
            FilaEncabezado = 1;
        }

        ClasificarCatalogo = proveedor.ClasificaCatalogo;
        IsBusy = false;
        FilasLeidas = 0;
        MensajeEstado = null;
        MensajeError = null;
        UltimoResultado = null;
        ImportacionCompletada = false;
        MensajeExito = null;
        DialogResult = false;
    }

    [RelayCommand]
    private void ExaminarArchivo()
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Seleccionar planilla para {Proveedor?.RazonSocial ?? "proveedor"}",
            Filter = "Planillas Excel y CSV (*.xlsx;*.csv)|*.xlsx;*.csv|Todos los archivos (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            RutaArchivo = dialog.FileName;
            MensajeError = null;
            MensajeEstado = $"Archivo seleccionado: {Path.GetFileName(dialog.FileName)}";
        }
    }

    [RelayCommand]
    private async Task ImportarPlanillaAsync(CancellationToken cancellationToken)
    {
        if (!PuedeImportar || Proveedor is null || string.IsNullOrWhiteSpace(RutaArchivo))
        {
            return;
        }

        IsBusy = true;
        FilasLeidas = 0;
        MensajeError = null;
        MensajeEstado = "Iniciando lectura streaming de planilla con MiniExcel...";

        try
        {
            using var fileStream = File.OpenRead(RutaArchivo);

            var mapeo = new MapeoColumnasDto
            {
                IdProveedor = Proveedor.IdProveedor,
                ColumnaCodigo = ColumnaCodigo.Trim(),
                ColumnaCodigoBarras = Opcional(ColumnaCodigoBarras),
                ColumnaDescripcion = ColumnaDescripcion.Trim(),
                ColumnaPrecioCosto = ColumnaPrecio.Trim(),
                ColumnaRubro = Opcional(ColumnaRubro),
                ColumnaCategoria = Opcional(ColumnaCategoria),
                ColumnaMarca = Opcional(ColumnaMarca),
                FilaEncabezado = FilaEncabezado,
                ClasificarCatalogo = ClasificarCatalogo,
                ExtensionArchivo = Path.GetExtension(RutaArchivo)
            };

            var progreso = new Progress<int>(filas =>
            {
                FilasLeidas = filas;
                MensajeEstado = $"Leyendo planilla... ({filas:N0} filas leídas)";
            });

            UltimoResultado = await Task.Run(
                () => _proveedorService.ImportarPlanillaProveedorAsync(fileStream, mapeo, progreso, cancellationToken),
                cancellationToken);

            MensajeEstado = $"Importación finalizada con éxito en {UltimoResultado.TiempoTranscurrido.TotalSeconds:N1}s.";
            MensajeExito = ConstruirMensajeExito(UltimoResultado);
            ImportacionCompletada = true;
            DialogResult = true;
        }
        catch (OperationCanceledException)
        {
            MensajeEstado = "Importación cancelada.";
        }
        catch (Exception ex) when (cancellationToken.IsCancellationRequested ||
                                   ex.InnerException is OperationCanceledException ||
                                   ex.Message.Contains("Operation cancelled by user", StringComparison.OrdinalIgnoreCase))
        {
            MensajeEstado = "Importación cancelada.";
        }
        catch (InvalidDataException ex)
        {
            // Planilla que no coincide con el mapeo (columna o fila de encabezado inexistente):
            // es un error de configuración del usuario, no una falla del sistema.
            _logger.LogWarning(ex, "Planilla incompatible con el mapeo para el proveedor {IdProveedor}", Proveedor?.IdProveedor);
            MensajeError = ex.Message;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error durante la importación de planilla para el proveedor {IdProveedor}", Proveedor?.IdProveedor);
            MensajeError = $"Error al importar: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Una columna opcional vacía viaja como nula: el parser la interpreta como "la planilla no la trae".</summary>
    private static string? Opcional(string? nombreColumna)
    {
        return string.IsNullOrWhiteSpace(nombreColumna) ? null : nombreColumna.Trim();
    }

    private static string ConstruirMensajeExito(ResultadoImportacionDto resultado)
    {
        var resumen = $"Se importaron {resultado.NuevosRegistros:N0} artículos nuevos y se actualizaron " +
                      $"{resultado.PreciosActualizados:N0} precios en {resultado.TiempoTranscurrido.TotalSeconds:N1}s.";

        return resultado.FilasConError > 0
            ? $"{resumen} Se omitieron {resultado.FilasConError:N0} filas con error."
            : resumen;
    }

    private bool PuedeVerDetalle =>
        UltimoResultado is { NuevosDetalle.Count: > 0 } or { PreciosDetalle.Count: > 0 };

    /// <summary>Abre el detalle de los ítems nuevos y de los precios que cambiaron.</summary>
    [RelayCommand(CanExecute = nameof(PuedeVerDetalle))]
    private void VerDetalle()
    {
        if (UltimoResultado is { } resultado)
        {
            _dialogService.MostrarDetalleImportacion(resultado);
        }
    }

    [RelayCommand]
    private void Cerrar(Window window)
    {
        window.DialogResult = DialogResult;
        window.Close();
    }
}
