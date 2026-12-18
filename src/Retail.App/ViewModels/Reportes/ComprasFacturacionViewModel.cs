using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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
/// Herramienta "Compras y facturación" del monitor del monotributo (MM-27): el Gerente elige el período, la agrupación
/// (día, semana o mes), la forma de acumular (por período, acumulado o ventana móvil de N meses), si ve los remitos y el
/// umbral, y compara las compras facturadas con lo facturado. Vive dentro de <see cref="MonitorMonotributoViewModel"/>
/// y comparte su fila de accesos a datos.
/// </summary>
public partial class ComprasFacturacionViewModel : ObservableObject, IDisposable
{
    public const string TextoIntroduccion =
        "Compará lo que te facturaron tus proveedores con lo que facturaste vos: ARCA ve las dos puntas.";

    public const string TextoPeriodoParcial =
        "El último período todavía no terminó: su relación puede engañar, por eso se dibuja punteado.";

    public const string TextoRemitos =
        "Los remitos se muestran aparte y no cuentan para la relación: ARCA solo ve las facturas emitidas a tu CUIT.";

    public const string NombreReferenciaTope = "Tope de la categoría declarada";

    private const string MensajeErrorInesperado = "No se pudo calcular la comparación. Intentá de nuevo en unos segundos.";

    private CargaSerializada _carga = new();
    private bool _filaPropia = true;
    private readonly IComprasFacturacionService _servicio;
    private readonly IExportacionReportesService _exportacion;
    private readonly ICurrentUserSession _sesion;
    private readonly IReporteDialogService _dialogos;
    private readonly ILogger<ComprasFacturacionViewModel> _logger;

    private ComprasFacturacionDto? _resultado;

    public ComprasFacturacionViewModel(
        IComprasFacturacionService servicio,
        IExportacionReportesService exportacion,
        ICurrentUserSession sesion,
        IReporteDialogService dialogos,
        TimeProvider? reloj = null,
        ILogger<ComprasFacturacionViewModel>? logger = null)
    {
        _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        _exportacion = exportacion ?? throw new ArgumentNullException(nameof(exportacion));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
        _logger = logger ?? NullLogger<ComprasFacturacionViewModel>.Instance;

        // Por defecto, los 12 meses que mira ARCA: del día 1 de hace 11 meses hasta hoy.
        var hoy = DateOnly.FromDateTime((reloj ?? TimeProvider.System).GetLocalNow().DateTime);
        _hasta = hoy.ToDateTime(TimeOnly.MinValue);
        _desde = new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(-11).ToDateTime(TimeOnly.MinValue);
    }

    // ---------------------------------------------------------------- Parámetros

    public IReadOnlyList<AgrupacionTemporalEnum> Agrupaciones { get; } = Enum.GetValues<AgrupacionTemporalEnum>();

    public IReadOnlyList<ModoAcumulacionEnum> Modos { get; } = Enum.GetValues<ModoAcumulacionEnum>();

    /// <summary>De 2 a 12 meses (FiltroComprasFacturacionValidator).</summary>
    public IReadOnlyList<int> OpcionesMesesVentana { get; } = Enumerable.Range(2, 11).ToList();

    [ObservableProperty]
    private DateTime _desde;

    [ObservableProperty]
    private DateTime _hasta;

    [ObservableProperty]
    private AgrupacionTemporalEnum _agrupacion = AgrupacionTemporalEnum.Mes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarMesesVentana))]
    private ModoAcumulacionEnum _modo = ModoAcumulacionEnum.PorPeriodo;

    [ObservableProperty]
    private int _mesesVentana = FiltroComprasFacturacionDto.MesesVentanaPorDefecto;

    [ObservableProperty]
    private bool _incluirRemitos;

    /// <summary>Umbral en texto con el formato es-AR ("100" o "87,5"); se interpreta al calcular.</summary>
    [ObservableProperty]
    private string _umbral = "100";

    /// <summary>La cantidad de meses solo tiene sentido con la ventana móvil.</summary>
    public bool MostrarMesesVentana => Modo == ModoAcumulacionEnum.VentanaMovil;

    // ---------------------------------------------------------------- Estado

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CalcularCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarExcelCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    private bool _estaCargando;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CalcularCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarExcelCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    private bool _estaExportando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportarExcelCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    private bool _tieneResultado;

    // ---------------------------------------------------------------- Resultado

    [ObservableProperty]
    private GraficoPantalla _graficoImportes = GraficoPantalla.Vacio;

    [ObservableProperty]
    private GraficoPantalla _graficoRelacion = GraficoPantalla.Vacio;

    [ObservableProperty]
    private IReadOnlyList<FilaComprasFacturacion> _filas = [];

    [ObservableProperty]
    private string _totalFacturadoTexto = string.Empty;

    [ObservableProperty]
    private string _totalComprasTexto = string.Empty;

    [ObservableProperty]
    private string _totalRemitosTexto = string.Empty;

    [ObservableProperty]
    private string _relacionTotalTexto = string.Empty;

    [ObservableProperty]
    private string _resumenTexto = string.Empty;

    [ObservableProperty]
    private SeveridadAvisoEnum _resumenSeveridad = SeveridadAvisoEnum.Informacion;

    [ObservableProperty]
    private string _umbralTexto = string.Empty;

    [ObservableProperty]
    private bool _mostrarRemitos;

    [ObservableProperty]
    private bool _hayPeriodoParcial;

    [ObservableProperty]
    private bool _hayTope;

    [ObservableProperty]
    private string _topeTexto = string.Empty;

    private int IdActor => _sesion.IdUsuario ?? 0;

    // ---------------------------------------------------------------- Comandos

    /// <summary>La ventana móvil suma meses completos: al elegirla, la agrupación pasa a mes.</summary>
    partial void OnModoChanged(ModoAcumulacionEnum value)
    {
        if (value == ModoAcumulacionEnum.VentanaMovil)
        {
            Agrupacion = AgrupacionTemporalEnum.Mes;
        }
    }

    [RelayCommand(CanExecute = nameof(PuedeCalcular))]
    public async Task CalcularAsync()
    {
        if (!decimal.TryParse(Umbral, NumberStyles.Number, FormatoReporte.Cultura, out var umbral))
        {
            MensajeError = "Ingresá el umbral como un número, por ejemplo 100.";
            return;
        }

        var filtro = new FiltroComprasFacturacionDto
        {
            Desde = DateOnly.FromDateTime(Desde),
            Hasta = DateOnly.FromDateTime(Hasta),
            Agrupacion = Agrupacion,
            Modo = Modo,
            MesesVentana = MesesVentana,
            IncluirRemitos = IncluirRemitos,
            UmbralPorcentaje = umbral
        };

        MensajeError = null;
        EstaCargando = true;

        // Operación y no carga reemplazable: comparte la fila del Tablero y no debe cancelar la consulta de otro reporte.
        var idActor = IdActor;
        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _servicio.ObtenerAsync(idActor, filtro, token), token),
            Presentar,
            InformarError);

        EstaCargando = false;
    }

    private bool PuedeCalcular() => !EstaCargando && !EstaExportando;

    [RelayCommand(CanExecute = nameof(PuedeExportar))]
    public Task ExportarExcelAsync() => ExportarAsync(FormatoExportacionEnum.Excel);

    [RelayCommand(CanExecute = nameof(PuedeExportar))]
    public Task ExportarPdfAsync() => ExportarAsync(FormatoExportacionEnum.Pdf);

    private bool PuedeExportar() => TieneResultado && !EstaCargando && !EstaExportando;

    /// <summary>
    /// Pasa a usar la fila de accesos a datos de quien lo aloja (el monitor, que a su vez usa la del Tablero): todos
    /// comparten el DbContext y no pueden consultar al mismo tiempo (H-19). La fila ajena no la cierra <see cref="Dispose"/>.
    /// </summary>
    public void UsarFila(CargaSerializada carga)
    {
        ArgumentNullException.ThrowIfNull(carga);

        if (_filaPropia)
        {
            _carga.Dispose();
            _filaPropia = false;
        }

        _carga = carga;
    }

    public void Dispose()
    {
        if (_filaPropia)
        {
            _carga.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    // ---------------------------------------------------------------- Exportación (RF-26)

    private async Task ExportarAsync(FormatoExportacionEnum formato)
    {
        var resultado = _resultado;
        if (resultado is null)
        {
            return;
        }

        var ruta = _dialogos.ElegirArchivoDestino($"Compras-y-facturacion-{resultado.Filtro.Hasta:yyyy-MM-dd}", formato);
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
                    // Ley 4: ni crear el archivo ni generar el documento corren en el hilo de UI.
                    await using var destino = await Task.Run(() => _dialogos.AbrirArchivoDestino(ruta));
                    archivoAbierto = true;
                    await _exportacion.ExportarAsync(idActor, resultado, formato, destino);

                    _dialogos.MostrarExito($"Comparación guardada en {ruta}");
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(ex, "No se pudo guardar la comparación de compras en {Ruta}: {Mensaje}", ruta, ex.Message);
                    BorrarArchivoParcial(ruta, archivoAbierto);

                    var reintentar = _dialogos.ConfirmarReintento(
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

    private void BorrarArchivoParcial(string ruta, bool archivoAbierto)
    {
        if (archivoAbierto)
        {
            _dialogos.EliminarArchivoParcial(ruta);
        }
    }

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
                _logger.LogError(ex, "Error en la comparación de compras y facturación: {Mensaje}", ex.Message);
                MensajeError = MensajeErrorInesperado;
                break;
        }
    }

    // ---------------------------------------------------------------- Presentación

    private void Presentar(ComprasFacturacionDto resultado)
    {
        _resultado = resultado;
        TieneResultado = true;

        var filtro = resultado.Filtro;
        var etiquetas = resultado.Filas.Select(f => FormatoReporte.EtiquetaPeriodo(f.InicioPeriodo, filtro.Agrupacion)).ToList();
        var ultimoParcial = resultado.Filas.Count > 0 && resultado.Filas[^1].Parcial;

        var series = new List<SerieComparada>
        {
            new("Facturado", resultado.Filas.Select(f => f.Facturado).ToList()),
            new("Compras facturadas", resultado.Filas.Select(f => f.ComprasFacturadas).ToList())
        };
        if (filtro.IncluirRemitos)
        {
            series.Add(new SerieComparada("Remitos", resultado.Filas.Select(f => f.Remitos).ToList()));
        }

        // Barras para comparar períodos sueltos; líneas cuando cada punto incluye a los anteriores o son muchos días.
        var comoBarras = filtro.Modo == ModoAcumulacionEnum.PorPeriodo && filtro.Agrupacion != AgrupacionTemporalEnum.Dia;
        GraficoImportes = ConstructorGraficos.ComparacionPorPeriodo(
            etiquetas,
            series,
            comoBarras,
            resultado.TopeCategoriaDeclarada,
            NombreReferenciaTope,
            ultimoPuntoParcial: ultimoParcial && !comoBarras);

        UmbralTexto = $"Umbral: {FormatoReporte.Porcentaje(filtro.UmbralPorcentaje)} de lo facturado";
        GraficoRelacion = ConstructorGraficos.RelacionConUmbral(
            "Compras / facturado",
            etiquetas,
            resultado.Filas.Select(f => f.RelacionPorcentual).ToList(),
            filtro.UmbralPorcentaje,
            "Umbral",
            ultimoParcial);

        Filas = resultado.Filas
            .Select(f => new FilaComprasFacturacion(
                EtiquetaTabla(f.InicioPeriodo, filtro.Agrupacion),
                FormatoReporte.MonedaSinCentavos(f.Facturado),
                FormatoReporte.MonedaSinCentavos(f.ComprasFacturadas),
                FormatoReporte.MonedaSinCentavos(f.Remitos),
                f.RelacionPorcentual is decimal relacion ? FormatoReporte.Porcentaje(relacion) : "-",
                TextosMonotributo.TituloRelacion(f.Estado),
                EsAlerta(f.Estado),
                f.Parcial))
            .ToList();

        TotalFacturadoTexto = FormatoReporte.MonedaSinCentavos(resultado.TotalFacturado);
        TotalComprasTexto = FormatoReporte.MonedaSinCentavos(resultado.TotalComprasFacturadas);
        TotalRemitosTexto = FormatoReporte.MonedaSinCentavos(resultado.TotalRemitos);
        RelacionTotalTexto = resultado.RelacionTotal is decimal total ? FormatoReporte.Porcentaje(total) : "-";
        MostrarRemitos = filtro.IncluirRemitos;
        HayPeriodoParcial = ultimoParcial;
        HayTope = resultado.TopeCategoriaDeclarada is not null;
        TopeTexto = resultado.TopeCategoriaDeclarada is decimal tope
            ? $"{NombreReferenciaTope} ({resultado.CategoriaDeclarada}): {FormatoReporte.MonedaSinCentavos(tope)}. Si las compras de 12 meses lo superan, ARCA puede recategorizarte de oficio."
            : string.Empty;

        (ResumenTexto, ResumenSeveridad) = Resumir(resultado);
    }

    private static (string Texto, SeveridadAvisoEnum Severidad) Resumir(ComprasFacturacionDto resultado)
    {
        if (resultado.EstadoTotal is EstadoRelacionComprasEnum.SuperaUmbral or EstadoRelacionComprasEnum.SinFacturacion)
        {
            return ("En el total del período las compras facturadas superan el umbral sobre lo facturado.", SeveridadAvisoEnum.Peligro);
        }

        if (resultado.PeriodosConAlerta > 0)
        {
            return (
                $"{FormatoReporte.Entero(resultado.PeriodosConAlerta)} de {FormatoReporte.Entero(resultado.Filas.Count)} períodos superan el umbral, " +
                "pero el total del período está en orden: probá el modo acumulado para ver si se compensan.",
                SeveridadAvisoEnum.Advertencia);
        }

        return ("Ningún período supera el umbral.", SeveridadAvisoEnum.Exito);
    }

    private static bool EsAlerta(EstadoRelacionComprasEnum estado) =>
        estado is EstadoRelacionComprasEnum.SuperaUmbral or EstadoRelacionComprasEnum.SinFacturacion;

    private static string EtiquetaTabla(DateOnly inicio, AgrupacionTemporalEnum agrupacion)
    {
        return agrupacion switch
        {
            AgrupacionTemporalEnum.Mes => inicio.ToString("MMMM yyyy", FormatoReporte.Cultura),
            AgrupacionTemporalEnum.Semana => $"Semana del {inicio.ToString("dd/MM/yyyy", FormatoReporte.Cultura)}",
            _ => inicio.ToString("dd/MM/yyyy", FormatoReporte.Cultura)
        };
    }
}

/// <summary>Un período de la tabla de "Compras y facturación", con los importes ya formateados.</summary>
/// <param name="Periodo">Mes, semana o día.</param>
/// <param name="Facturado">Lo facturado.</param>
/// <param name="Compras">Las compras facturadas.</param>
/// <param name="Remitos">Las compras con remito (solo se muestran si el Gerente las pidió).</param>
/// <param name="Relacion">Compras sobre facturado, en %; "-" sin facturación.</param>
/// <param name="Estado">Texto del estado de la relación.</param>
/// <param name="EsAlerta">Supera el umbral o tiene compras sin facturación: la fila se resalta.</param>
/// <param name="Parcial">El período no terminó.</param>
public sealed record FilaComprasFacturacion(
    string Periodo,
    string Facturado,
    string Compras,
    string Remitos,
    string Relacion,
    string Estado,
    bool EsAlerta,
    bool Parcial);
