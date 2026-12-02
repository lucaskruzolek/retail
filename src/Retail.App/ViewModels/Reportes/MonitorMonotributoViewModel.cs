using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Helpers;
using Retail.App.Navegacion;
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
/// ViewModel del monitor del monotributo (IU-16, RF-35), el séptimo reporte del Tablero (MM-25): consulta la situación del comercio con
/// <see cref="IMonitorMonotributoService"/> en segundo plano (Ley 4) y la presenta en bloques ya formateados en es-AR:
/// categoría y nivel, próxima recategorización, gráfico, parámetros y controles complementarios. Cubre los estados
/// especiales (emisor no monotributista, sin escala, sin perfil) y exporta el resumen a PDF (MM-20).
/// </summary>
public partial class MonitorMonotributoViewModel : ObservableObject, IDisposable
{
    private const string MensajeErrorInesperado =
        "Ocurrió un error inesperado. Intente nuevamente; si el problema continúa, avise al administrador del sistema.";

    public const string TextoNoAplica =
        "El comercio está configurado como Responsable Inscripto: el monitor de monotributo no aplica.";

    public const string TextoSinEscala =
        "No hay una escala del monotributo vigente. Cargala en Ajustes para que el monitor pueda calcular la categoría.";

    public const string TextoSinPerfil =
        "Cargá la categoría y los parámetros declarados en Ajustes para un cálculo completo.";

    public const string NotaCompras =
        "La causal suma también los gastos; para servicios el porcentaje es 40 %.";

    public const string NotaCobros =
        "ARCA ve las acreditaciones bancarias: si cobrás más de lo que facturás, puede pedirte explicaciones.";

    private CargaSerializada _carga = new();
    private bool _filaPropia = true;
    private readonly IMonitorMonotributoService _servicio;
    private readonly ICurrentUserSession _sesion;
    private readonly IReporteDialogService _dialogos;
    private readonly INavegacionSecciones? _navegacion;
    private readonly ILogger<MonitorMonotributoViewModel> _logger;

    private SituacionMonotributoDto? _situacion;

    public MonitorMonotributoViewModel(
        IMonitorMonotributoService servicio,
        ICurrentUserSession sesion,
        IReporteDialogService dialogos,
        INavegacionSecciones? navegacion = null,
        ILogger<MonitorMonotributoViewModel>? logger = null)
    {
        _servicio = servicio ?? throw new ArgumentNullException(nameof(servicio));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
        _navegacion = navegacion;
        _logger = logger ?? NullLogger<MonitorMonotributoViewModel>.Instance;
    }

    // ---------------------------------------------------------------- Estado de la pantalla

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActualizarCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    private bool _estaCargando;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ActualizarCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportarPdfCommand))]
    private bool _estaExportando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>Ya llegó una situación (aunque sea "no aplica"): distingue la primera carga de una actualización.</summary>
    [ObservableProperty]
    private bool _tieneSituacion;

    // ---------------------------------------------------------------- Estados especiales

    [ObservableProperty]
    private bool _mostrarNoAplica;


    [ObservableProperty]
    private bool _mostrarSinEscala;


    /// <summary>Hay escala y emisor monotributista: se muestran los bloques de cálculo.</summary>
    [ObservableProperty]
    private bool _mostrarContenido;

    [ObservableProperty]
    private bool _mostrarSinPerfil;


    [ObservableProperty]
    private bool _mostrarEscalaDesactualizada;

    [ObservableProperty]
    private string _textoEscalaDesactualizada = string.Empty;

    [ObservableProperty]
    private bool _mostrarHistoriaIncompleta;

    [ObservableProperty]
    private string _textoHistoriaIncompleta = string.Empty;

    // ---------------------------------------------------------------- Tarjeta principal

    [ObservableProperty]
    private string _categoriaDeclaradaTexto = "-";

    [ObservableProperty]
    private string _categoriaCorrespondienteTexto = "-";

    [ObservableProperty]
    private string _parametroLimitanteTexto = string.Empty;

    [ObservableProperty]
    private string _nivelTitulo = string.Empty;

    [ObservableProperty]
    private string _nivelExplicacion = string.Empty;

    /// <summary>Título y explicación del nivel en una sola frase, para la franja de la tarjeta principal.</summary>
    public string NivelMensaje => $"{NivelTitulo}. {NivelExplicacion}";

    [ObservableProperty]
    private SeveridadAvisoEnum _nivelSeveridad = SeveridadAvisoEnum.Informacion;

    [ObservableProperty]
    private string _ingresos12MesesTexto = string.Empty;

    [ObservableProperty]
    private string _topeDeclaradaTexto = string.Empty;

    [ObservableProperty]
    private string _porcentajeTexto = string.Empty;

    /// <summary>Porcentaje del tope para la barra de progreso, acotado a 0-100.</summary>
    [ObservableProperty]
    private double _porcentajeBarra;

    [ObservableProperty]
    private string _ventanaTexto = string.Empty;

    // ---------------------------------------------------------------- Próxima recategorización

    [ObservableProperty]
    private string _periodoTexto = string.Empty;

    [ObservableProperty]
    private string _cierreSemestreTexto = string.Empty;

    [ObservableProperty]
    private string _vencimientoTexto = string.Empty;

    [ObservableProperty]
    private string _acumuladoTexto = string.Empty;

    [ObservableProperty]
    private string _proyeccionTexto = string.Empty;

    [ObservableProperty]
    private string _categoriaProyectadaTexto = "-";

    // ---------------------------------------------------------------- Gráfico y parámetros

    [ObservableProperty]
    private GraficoPantalla _grafico = GraficoPantalla.Vacio;

    /// <summary>Hay una línea de tope mensual en el gráfico (solo con la categoría declarada).</summary>
    [ObservableProperty]
    private bool _hayTopeMensual;

    [ObservableProperty]
    private string _topeMensualTexto = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<FilaParametroMonotributo> _parametros = [];

    // ---------------------------------------------------------------- Controles complementarios

    [ObservableProperty]
    private string _cobrosElectronicosTexto = string.Empty;

    [ObservableProperty]
    private string _facturadoTexto = string.Empty;

    [ObservableProperty]
    private string _vendidoSinFacturarTexto = string.Empty;

    [ObservableProperty]
    private bool _alertaCoherencia;


    [ObservableProperty]
    private bool _mostrarCompras;

    [ObservableProperty]
    private string _comprasTexto = string.Empty;

    [ObservableProperty]
    private string _limiteComprasTexto = string.Empty;

    [ObservableProperty]
    private bool _alertaCompras;


    [ObservableProperty]
    private string _precioMaximoTexto = string.Empty;

    [ObservableProperty]
    private string _cantidadSobrePrecioTexto = string.Empty;

    [ObservableProperty]
    private bool _haySobrePrecio;

    [ObservableProperty]
    private IReadOnlyList<FilaArticuloSobrePrecio> _articulosSobrePrecio = [];

    // ---------------------------------------------------------------- Carga

    private int IdActor => _sesion.IdUsuario ?? 0;

    /// <summary>
    /// Consulta la situación. Si ya hay una, no vuelve a consultar: la vista se recrea al volver a la página y
    /// <see cref="ActualizarCommand"/> es el camino explícito para refrescar.
    /// </summary>
    [RelayCommand]
    public async Task CargarAsync()
    {
        if (_situacion is not null)
        {
            return;
        }

        await ConsultarAsync();
    }

    [RelayCommand(CanExecute = nameof(PuedeActualizar))]
    public Task ActualizarAsync() => ConsultarAsync();

    private bool PuedeActualizar() => !EstaCargando && !EstaExportando;

    private async Task ConsultarAsync()
    {
        MensajeError = null;
        EstaCargando = true;

        // Operación y no carga reemplazable: con la fila compartida del Tablero, una consulta de otro reporte no debe
        // cancelar esta (ni al revés), solo esperar su turno sobre el DbContext.
        var idActor = IdActor;
        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _servicio.ObtenerSituacionAsync(idActor, token), token),
            Presentar,
            InformarError);

        EstaCargando = false;
    }

    /// <summary>
    /// Pasa a usar la fila de accesos a datos de la pantalla que lo aloja (el Tablero): el monitor y los reportes comparten
    /// su DbContext y no pueden consultar al mismo tiempo (H-19). La fila propia se descarta; la ajena no es de este
    /// ViewModel, así que <see cref="Dispose"/> no la cierra.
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

    /// <summary>Lleva al Gerente a Ajustes, donde se cargan el perfil y la escala (estados especiales de la página).</summary>
    [RelayCommand]
    public void IrAAjustes() => _navegacion?.IrA("ajustes");

    public void Dispose()
    {
        if (_filaPropia)
        {
            _carga.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    // ---------------------------------------------------------------- Exportación (MM-20)

    [RelayCommand(CanExecute = nameof(PuedeExportar))]
    public async Task ExportarPdfAsync()
    {
        var situacion = _situacion;
        if (situacion is null || !situacion.Aplica || !situacion.HayEscala)
        {
            return;
        }

        var ruta = _dialogos.ElegirArchivoDestino($"Monotributo-{situacion.Hoy:yyyy-MM-dd}", FormatoExportacionEnum.Pdf);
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
                    // Ley 4: crear el archivo no corre en el hilo de UI; la generación del documento tampoco.
                    await using var destino = await Task.Run(() => _dialogos.AbrirArchivoDestino(ruta));
                    archivoAbierto = true;
                    await _servicio.ExportarPdfAsync(idActor, situacion, destino);

                    _dialogos.MostrarExito($"Resumen guardado en {ruta}");
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogWarning(ex, "No se pudo guardar el resumen del monotributo en {Ruta}: {Mensaje}", ruta, ex.Message);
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

    private bool PuedeExportar() =>
        _situacion is { Aplica: true, HayEscala: true } && !EstaCargando && !EstaExportando;

    private void BorrarArchivoParcial(string ruta, bool archivoAbierto)
    {
        if (archivoAbierto)
        {
            _dialogos.EliminarArchivoParcial(ruta);
        }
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
                _logger.LogError(ex, "Error en el monitor del monotributo: {Mensaje}", ex.Message);
                MensajeError = MensajeErrorInesperado;
                break;
        }
    }

    // ---------------------------------------------------------------- Presentación

    private void Presentar(SituacionMonotributoDto situacion)
    {
        _situacion = situacion;
        TieneSituacion = true;

        MostrarNoAplica = !situacion.Aplica;
        MostrarSinEscala = situacion.Aplica && !situacion.HayEscala;
        MostrarContenido = situacion.Aplica && situacion.HayEscala;
        MostrarSinPerfil = MostrarContenido && !situacion.TienePerfil;

        MostrarEscalaDesactualizada = MostrarContenido && situacion.EscalaDesactualizada;
        TextoEscalaDesactualizada = MostrarEscalaDesactualizada
            ? $"La escala cargada rige desde hace {situacion.MesesDeAntiguedadEscala} meses: verificá en ARCA si cambió y actualizala en Ajustes."
            : string.Empty;

        MostrarHistoriaIncompleta = MostrarContenido && situacion.HistoriaIncompleta;
        TextoHistoriaIncompleta = MostrarHistoriaIncompleta
            ? situacion.PrimerMesConDatosFiscales is DateOnly desde
                ? $"Hay datos fiscales desde {PresentacionMonotributo.MesLargo(desde)}: los totales de 12 meses pueden estar incompletos."
                : "Todavía no hay comprobantes autorizados: los totales de 12 meses están en cero."
            : string.Empty;

        if (MostrarContenido)
        {
            PresentarContenido(situacion);
        }
        else
        {
            LimpiarContenido();
        }

        ExportarPdfCommand.NotifyCanExecuteChanged();
    }

    private void PresentarContenido(SituacionMonotributoDto s)
    {
        CategoriaDeclaradaTexto = s.CategoriaDeclarada?.ToString() ?? "-";
        CategoriaCorrespondienteTexto = TextoCategoria(s.CategoriaCorrespondiente);
        var limitante = s.CategoriaCorrespondiente?.ParametroLimitante ?? ParametroMonotributoEnum.Ingresos;
        ParametroLimitanteTexto = $"Parámetro limitante: {TextosMonotributo.NombreParametro(limitante).ToLower(FormatoReporte.Cultura)}";

        NivelTitulo = TextosMonotributo.TituloNivel(s.Nivel);
        NivelExplicacion = TextosMonotributo.ExplicacionNivel(s.Nivel);
        NivelSeveridad = PresentacionMonotributo.Severidad(s.Nivel);
        OnPropertyChanged(nameof(NivelMensaje));

        Ingresos12MesesTexto = FormatoReporte.MonedaSinCentavos(s.Ingresos12Meses);
        VentanaTexto = $"Desde {PresentacionMonotributo.MesLargo(s.Ventana12MesesDesde)} hasta {PresentacionMonotributo.MesLargo(s.Hoy)}";
        TopeDeclaradaTexto = s.TienePerfil ? FormatoReporte.MonedaSinCentavos(s.TopeCategoriaDeclarada) : "Sin categoría declarada";
        PorcentajeTexto = s.TienePerfil ? FormatoReporte.Porcentaje(s.PorcentajeDelTope) : string.Empty;
        PorcentajeBarra = s.TienePerfil ? Math.Clamp((double)s.PorcentajeDelTope, 0d, 100d) : 0d;

        PeriodoTexto = $"{PresentacionMonotributo.FechaCorta(s.PeriodoDesde)} al {PresentacionMonotributo.FechaCorta(s.PeriodoHasta)}";
        CierreSemestreTexto = PresentacionMonotributo.FechaLarga(s.CierreSemestre);
        VencimientoTexto = s.Hoy <= s.VencimientoTramite
            ? $"Tenés tiempo hasta el {PresentacionMonotributo.FechaLarga(s.VencimientoTramite)}"
            : $"El trámite venció el {PresentacionMonotributo.FechaLarga(s.VencimientoTramite)}";
        AcumuladoTexto = FormatoReporte.MonedaSinCentavos(s.AcumuladoPeriodo);
        ProyeccionTexto = FormatoReporte.MonedaSinCentavos(s.ProyeccionPeriodo);
        CategoriaProyectadaTexto = TextoCategoria(s.CategoriaProyectada);

        // Barras de los 24 meses con el tope anual de la categoría declarada dividido 12: la regla se mide sobre 12 meses
        // móviles, pero un mes suelto sobre esa línea es la señal visual más simple de "este mes fuiste por encima del ritmo".
        decimal? topeMensual = s.TienePerfil && s.TopeCategoriaDeclarada > 0 ? s.TopeCategoriaDeclarada / 12m : null;
        HayTopeMensual = topeMensual is not null;
        TopeMensualTexto = topeMensual is decimal t ? $"Tope mensual equivalente: {FormatoReporte.MonedaSinCentavos(t)} (tope anual ÷ 12)" : string.Empty;
        Grafico = ConstructorGraficos.BarrasConReferencia(
            "Facturado",
            s.IngresosMensuales.Select(m => PresentacionMonotributo.MesCorto(m.Anio, m.Mes)).ToList(),
            s.IngresosMensuales.Select(m => m.Facturado).ToList(),
            topeMensual,
            "Tope mensual equivalente");

        Parametros = s.Parametros
            .Select(p => new FilaParametroMonotributo(
                TextosMonotributo.NombreParametro(p.Parametro),
                ValorParametro(p),
                p.Excluye ? "Excluido" : p.CategoriaExigida?.ToString() ?? "-",
                p.EsLimitante))
            .ToList();

        CobrosElectronicosTexto = FormatoReporte.MonedaSinCentavos(s.CobrosElectronicos12Meses);
        FacturadoTexto = FormatoReporte.MonedaSinCentavos(s.Ingresos12Meses);
        VendidoSinFacturarTexto = FormatoReporte.MonedaSinCentavos(s.VendidoSinFacturar12Meses);
        AlertaCoherencia = s.AlertaCoherencia;

        MostrarCompras = s.ControlComprasActivo;
        ComprasTexto = FormatoReporte.MonedaSinCentavos(s.Compras12Meses);
        LimiteComprasTexto = FormatoReporte.MonedaSinCentavos(s.LimiteCompras);
        AlertaCompras = s.AlertaCompras;

        PrecioMaximoTexto = FormatoReporte.MonedaSinCentavos(s.PrecioUnitarioMaximo);
        HaySobrePrecio = s.CantidadArticulosSobrePrecioMaximo > 0;
        CantidadSobrePrecioTexto = HaySobrePrecio
            ? $"{FormatoReporte.Entero(s.CantidadArticulosSobrePrecioMaximo)} artículos superan el precio unitario máximo"
              + (s.CantidadArticulosSobrePrecioMaximo > s.ArticulosSobrePrecioMaximo.Count
                  ? $" (se listan los {FormatoReporte.Entero(s.ArticulosSobrePrecioMaximo.Count)} más caros)"
                  : string.Empty)
            : "Ningún artículo supera el precio unitario máximo";
        ArticulosSobrePrecio = s.ArticulosSobrePrecioMaximo
            .Select(a => new FilaArticuloSobrePrecio(a.Codigo ?? string.Empty, a.Descripcion, FormatoReporte.MonedaSinCentavos(a.PrecioVenta)))
            .ToList();
    }

    private void LimpiarContenido()
    {
        CategoriaDeclaradaTexto = "-";
        CategoriaCorrespondienteTexto = "-";
        ParametroLimitanteTexto = string.Empty;
        NivelTitulo = string.Empty;
        NivelExplicacion = string.Empty;
        OnPropertyChanged(nameof(NivelMensaje));
        Grafico = GraficoPantalla.Vacio;
        HayTopeMensual = false;
        Parametros = [];
        ArticulosSobrePrecio = [];
        MostrarCompras = false;
        AlertaCoherencia = false;
        AlertaCompras = false;
        HaySobrePrecio = false;
    }

    private static string TextoCategoria(ResultadoCategoriaDto? resultado)
    {
        return resultado is null ? "-" : resultado.Excluido ? "Excluido" : resultado.Letra?.ToString() ?? "-";
    }

    private static string ValorParametro(ParametroEvaluadoDto parametro)
    {
        var unidad = TextosMonotributo.UnidadParametro(parametro.Parametro);

        return unidad == "$"
            ? FormatoReporte.MonedaSinCentavos(parametro.Valor)
            : $"{parametro.Valor.ToString("N0", FormatoReporte.Cultura)} {unidad}";
    }
}

/// <summary>Una fila de la tabla de parámetros de la página Monotributo.</summary>
/// <param name="Nombre">Parámetro del régimen.</param>
/// <param name="Valor">Valor declarado (o los ingresos de 12 meses), ya formateado.</param>
/// <param name="CategoriaExigida">Letra de la categoría que exige por sí solo, o "Excluido".</param>
/// <param name="EsLimitante">Es el parámetro que determina la categoría: se resalta.</param>
public sealed record FilaParametroMonotributo(string Nombre, string Valor, string CategoriaExigida, bool EsLimitante);

/// <summary>Un artículo que supera el precio unitario máximo, con el precio ya formateado.</summary>
public sealed record FilaArticuloSobrePrecio(string Codigo, string Descripcion, string Precio);
