using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.ExceptionServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.ViewModels.Comun;
using Retail.App.Views.Pages;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Fiscal;

/// <summary>
/// Consola Fiscal (IU-07, RF-18, FE-23), solo para el Gerente: lista paginada de los comprobantes no autorizados
/// (pendientes de emisión, inciertos y rechazados) con filtro por estado, reintento en lote secuencial con progreso y
/// cancelación, y reimpresión de la factura de un comprobante ya autorizado. Todo acceso a los servicios corre fuera del
/// hilo de UI y en la fila de accesos de la pantalla (Ley 4, H-19).
/// </summary>
public partial class ConsolaFiscalViewModel : ObservableObject, IDisposable
{
    private readonly IFiscalService _fiscalService;
    private readonly IVentaService _ventaService;
    private readonly ILiquidacionService _liquidacionService;
    private readonly IConfiguracionComercialService _configuracionService;
    private readonly ICurrentUserSession _sesion;
    private readonly INavigationService? _navigationService;
    private readonly ILogger<ConsolaFiscalViewModel> _logger;
    private readonly CargaSerializada _carga;

    private CancellationTokenSource? _cancelacionLote;
    private bool _actualizandoSeleccion;
    private bool _huboRespuesta;
    private bool _paginaFueraDeRango;

    public ConsolaFiscalViewModel(
        IFiscalService fiscalService,
        IVentaService ventaService,
        ILiquidacionService liquidacionService,
        IConfiguracionComercialService configuracionService,
        ICurrentUserSession sesion,
        ILogger<ConsolaFiscalViewModel> logger,
        INavigationService? navigationService = null)
    {
        _fiscalService = fiscalService ?? throw new ArgumentNullException(nameof(fiscalService));
        _ventaService = ventaService ?? throw new ArgumentNullException(nameof(ventaService));
        _liquidacionService = liquidacionService ?? throw new ArgumentNullException(nameof(liquidacionService));
        _configuracionService = configuracionService ?? throw new ArgumentNullException(nameof(configuracionService));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _navigationService = navigationService;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _carga = new CargaSerializada(_logger);

        FiltroEstado.CargarOpciones(
        [
            new OpcionFiltroColumna((int)EstadoComprobanteFiscalEnum.PendienteDeEmision, "Pendiente de emisión"),
            new OpcionFiltroColumna((int)EstadoComprobanteFiscalEnum.Incierto, "Incierto"),
            new OpcionFiltroColumna((int)EstadoComprobanteFiscalEnum.Rechazado, "Rechazado")
        ]);
        FiltroEstado.Aplicado += AlAplicarFiltro;
        Comprobantes.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EstaVacio));
    }

    // ------------------------------------------------------------------ //
    // Grilla, filtro y paginación                                         //
    // ------------------------------------------------------------------ //

    public ObservableCollection<ComprobanteFiscalFila> Comprobantes { get; } = new();

    /// <summary>Filtro de la columna Estado: sin casillas marcadas lista todos los no autorizados.</summary>
    public FiltroColumnaViewModel FiltroEstado { get; } = new("Estado");

    public IReadOnlyList<int> TamanosPaginaDisponibles { get; } = OpcionesPaginacion.Tamanos;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeRetrocederPagina))]
    [NotifyPropertyChangedFor(nameof(PuedeAvanzarPagina))]
    private int _paginaActual = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeAvanzarPagina))]
    private int _totalPaginas = 1;

    [ObservableProperty]
    private int _totalRegistros;

    [ObservableProperty]
    private int _tamanoPagina = 15;

    public bool PuedeRetrocederPagina => PaginaActual > 1;

    public bool PuedeAvanzarPagina => PaginaActual < TotalPaginas;

    public bool HayFiltrosActivos => FiltroEstado.HayFiltroActivo;

    // ------------------------------------------------------------------ //
    // Estado de la pantalla                                               //
    // ------------------------------------------------------------------ //

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaVacio))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeError))]
    [NotifyPropertyChangedFor(nameof(EstaVacio))]
    private string? _mensajeError;

    /// <summary>Error de la consulta: se muestra en el centro de la grilla con la salida de volver a intentar.</summary>
    public bool TieneMensajeError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>La consulta terminó sin errores y no devolvió filas: es el estado vacío amable de la consola.</summary>
    public bool EstaVacio => _huboRespuesta && !IsBusy && !TieneMensajeError && Comprobantes.Count == 0;

    public string TextoVacio => HayFiltrosActivos
        ? "Ningún comprobante coincide con el filtro."
        : "No hay comprobantes pendientes";

    public string DetalleVacio => HayFiltrosActivos
        ? "Quite el filtro de estado para ver todos los comprobantes no autorizados."
        : "Todas las ventas facturadas están autorizadas por ARCA.";

    /// <summary>Solo el Gerente opera la consola; el acceso ya lo restringe la navegación y esto lo repite por defensa.</summary>
    public bool EsGerente => _sesion.EsGerente;

    /// <summary>Sin CUIT cargado la facturación está inactiva (FE-31): la consola avisa, pero lo anterior sigue disponible.</summary>
    [ObservableProperty]
    private bool _facturacionInactiva;

    // ------------------------------------------------------------------ //
    // Aviso (resultado del lote o de una reimpresión)                      //
    // ------------------------------------------------------------------ //

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneAviso))]
    [NotifyPropertyChangedFor(nameof(AvisoEsExito))]
    [NotifyPropertyChangedFor(nameof(AvisoEsAdvertencia))]
    [NotifyPropertyChangedFor(nameof(AvisoEsError))]
    private string? _textoAviso;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvisoEsExito))]
    [NotifyPropertyChangedFor(nameof(AvisoEsAdvertencia))]
    [NotifyPropertyChangedFor(nameof(AvisoEsError))]
    private NivelAvisoConsola _nivelAviso = NivelAvisoConsola.Exito;

    public bool TieneAviso => !string.IsNullOrWhiteSpace(TextoAviso);

    public bool AvisoEsExito => TieneAviso && NivelAviso == NivelAvisoConsola.Exito;

    public bool AvisoEsAdvertencia => TieneAviso && NivelAviso == NivelAvisoConsola.Advertencia;

    public bool AvisoEsError => TieneAviso && NivelAviso == NivelAvisoConsola.Error;

    [RelayCommand]
    private void CerrarAviso()
    {
        TextoAviso = null;
    }

    private void MostrarAviso(string texto, NivelAvisoConsola nivel)
    {
        NivelAviso = nivel;
        TextoAviso = texto;
    }

    // ------------------------------------------------------------------ //
    // Carga                                                               //
    // ------------------------------------------------------------------ //

    /// <summary>Lee si la facturación está activa y carga la primera página. La invoca la vista al mostrarse.</summary>
    public async Task InicializarAsync()
    {
        if (!EsGerente)
        {
            MensajeError = "La Consola Fiscal es solo para el Gerente.";
            _huboRespuesta = true;
            return;
        }

        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _configuracionService.ObtenerDatosFiscalesAsync(token), token),
            datos => FacturacionInactiva = !datos.FacturacionActiva,
            ex => _logger.LogWarning(ex, "No se pudo leer si la facturación está activa: {Mensaje}", ex.Message));

        PaginaActual = 1;
        await CargarComprobantesAsync();
    }

    /// <summary>Consulta la página actual con el filtro vigente (Ley 8: filtra y pagina SQL Server).</summary>
    public async Task CargarComprobantesAsync(CancellationToken cancellationToken = default)
    {
        if (!EsGerente)
        {
            return;
        }

        var consulta = new ConsultaComprobantesFiscalesDto
        {
            Estados = FiltroEstado.IdsAplicados.Select(id => (EstadoComprobanteFiscalEnum)id).ToList(),
            Pagina = PaginaActual,
            TamanoPagina = TamanoPagina
        };

        IsBusy = true;
        MensajeError = null;

        await _carga.EjecutarAsync(
            token => Task.Run(() => _fiscalService.ListarNoAutorizadosAsync(consulta, token), token),
            MostrarComprobantes,
            ex =>
            {
                _logger.LogError(ex, "Error al cargar los comprobantes no autorizados");
                MensajeError = "No se pudieron cargar los comprobantes.";
            },
            TimeSpan.Zero,
            cancellationToken);

        IsBusy = _carga.EnCurso;

        if (_paginaFueraDeRango)
        {
            _paginaFueraDeRango = false;
            PaginaActual = TotalPaginas;
            await CargarComprobantesAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private Task RecargarAsync()
    {
        return CargarComprobantesAsync();
    }

    private void MostrarComprobantes(ComprobantesFiscalesPaginadosDto resultado)
    {
        LimpiarFilas();
        foreach (var comprobante in resultado.Items)
        {
            var fila = new ComprobanteFiscalFila(comprobante);
            fila.PropertyChanged += AlCambiarFila;
            Comprobantes.Add(fila);
        }

        TotalRegistros = resultado.TotalRegistros;
        TotalPaginas = Math.Max(1, resultado.TotalPaginas);
        _huboRespuesta = true;

        // La página pedida ya no existe (se autorizó el último comprobante de la última página): hay que retroceder
        _paginaFueraDeRango = resultado.Items.Count == 0 && PaginaActual > TotalPaginas;

        ActualizarEstadoSeleccion();
        OnPropertyChanged(nameof(EstaVacio));
        OnPropertyChanged(nameof(TextoVacio));
        OnPropertyChanged(nameof(DetalleVacio));
    }

    private void LimpiarFilas()
    {
        foreach (var fila in Comprobantes)
        {
            fila.PropertyChanged -= AlCambiarFila;
        }

        Comprobantes.Clear();
    }

    partial void OnTamanoPaginaChanged(int value)
    {
        RecargarDesdePrimeraPagina();
    }

    private void AlAplicarFiltro(object? sender, EventArgs e)
    {
        ActualizarEstadoFiltros();
        RecargarDesdePrimeraPagina();
    }

    /// <summary>Quita el filtro de estado (sin avisar por su evento, que consultaría dos veces) y consulta una sola vez.</summary>
    [RelayCommand(CanExecute = nameof(HayFiltrosActivos))]
    private void LimpiarFiltros()
    {
        FiltroEstado.QuitarFiltro();
        ActualizarEstadoFiltros();
        RecargarDesdePrimeraPagina();
    }

    private void ActualizarEstadoFiltros()
    {
        OnPropertyChanged(nameof(HayFiltrosActivos));
        OnPropertyChanged(nameof(TextoVacio));
        OnPropertyChanged(nameof(DetalleVacio));
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
    }

    private void RecargarDesdePrimeraPagina()
    {
        PaginaActual = 1;
        _ = CargarComprobantesAsync();
    }

    [RelayCommand]
    private async Task PrimeraPaginaAsync()
    {
        if (PaginaActual != 1)
        {
            PaginaActual = 1;
            await CargarComprobantesAsync();
        }
    }

    [RelayCommand]
    private async Task PaginaAnteriorAsync()
    {
        if (PuedeRetrocederPagina)
        {
            PaginaActual--;
            await CargarComprobantesAsync();
        }
    }

    [RelayCommand]
    private async Task PaginaSiguienteAsync()
    {
        if (PuedeAvanzarPagina)
        {
            PaginaActual++;
            await CargarComprobantesAsync();
        }
    }

    [RelayCommand]
    private async Task UltimaPaginaAsync()
    {
        if (PaginaActual != TotalPaginas)
        {
            PaginaActual = TotalPaginas;
            await CargarComprobantesAsync();
        }
    }

    /// <summary>Va a una página puntual (los números de la barra de paginación); fuera de rango no hace nada.</summary>
    [RelayCommand]
    private async Task IrAPaginaAsync(int pagina)
    {
        if (pagina >= 1 && pagina <= TotalPaginas && pagina != PaginaActual)
        {
            PaginaActual = pagina;
            await CargarComprobantesAsync();
        }
    }

    // ------------------------------------------------------------------ //
    // Selección                                                           //
    // ------------------------------------------------------------------ //

    /// <summary>Casilla del encabezado: todas las filas de la página, ninguna o algunas (estado intermedio).</summary>
    [ObservableProperty]
    private bool? _seleccionarTodos = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HaySeleccionados))]
    private int _cantidadSeleccionados;

    public bool HaySeleccionados => CantidadSeleccionados > 0;

    partial void OnCantidadSeleccionadosChanged(int value)
    {
        ReintentarLoteCommand.NotifyCanExecuteChanged();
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
            foreach (var fila in Comprobantes.Where(f => f.PuedeSeleccionarse))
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

    [RelayCommand]
    private void LimpiarSeleccion()
    {
        SeleccionarTodos = false;
    }

    private void AlCambiarFila(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComprobanteFiscalFila.EstaSeleccionado) && !_actualizandoSeleccion)
        {
            ActualizarEstadoSeleccion();
        }
    }

    private void ActualizarEstadoSeleccion()
    {
        var seleccionables = Comprobantes.Count(f => f.PuedeSeleccionarse);
        var seleccionadas = Comprobantes.Count(f => f.EstaSeleccionado);
        CantidadSeleccionados = seleccionadas;

        _actualizandoSeleccion = true;
        try
        {
            SeleccionarTodos = seleccionadas == 0 ? false : seleccionadas == seleccionables ? true : null;
        }
        finally
        {
            _actualizandoSeleccion = false;
        }
    }

    // ------------------------------------------------------------------ //
    // Reintento en lote (FE-23)                                           //
    // ------------------------------------------------------------------ //

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoProgreso))]
    [NotifyPropertyChangedFor(nameof(ProgresoIndeterminado))]
    private bool _estaReintentando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoProgreso))]
    private int _progresoActual;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoProgreso))]
    [NotifyPropertyChangedFor(nameof(ProgresoIndeterminado))]
    private int _progresoTotal;

    public bool ProgresoIndeterminado => EstaReintentando && ProgresoTotal <= 0;

    public string TextoProgreso => EstaReintentando
        ? $"Reintentando {ProgresoActual} de {ProgresoTotal}. Un comprobante por vez, en orden de numeración."
        : string.Empty;

    partial void OnEstaReintentandoChanged(bool value)
    {
        ReintentarLoteCommand.NotifyCanExecuteChanged();
        CancelarLoteCommand.NotifyCanExecuteChanged();
    }

    private bool PuedeReintentarLote()
    {
        return EsGerente && HaySeleccionados && !EstaReintentando;
    }

    /// <summary>
    /// Reintenta los comprobantes marcados, de a uno y en el orden que fija el servicio (por talonario y número), con
    /// progreso y cancelable entre comprobante y comprobante. Al terminar, las filas se actualizan en el lugar y se
    /// muestra el resumen; si se cancela, lo ya procesado quedó guardado y la lista se vuelve a consultar.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeReintentarLote))]
    private async Task ReintentarLoteAsync()
    {
        var ids = Comprobantes
            .Where(f => f.EstaSeleccionado && f.PuedeSeleccionarse)
            .Select(f => f.IdComprobante)
            .ToList();
        if (ids.Count == 0)
        {
            return;
        }

        var idActor = _sesion.IdUsuario ?? 0;
        TextoAviso = null;
        ProgresoActual = 0;
        ProgresoTotal = ids.Count;
        EstaReintentando = true;
        IsBusy = true;

        using var cancelacion = new CancellationTokenSource();
        _cancelacionLote = cancelacion;

        // El Progress se crea en el hilo de UI: informa en él aunque el servicio trabaje en otro (Ley 4)
        var progreso = new Progress<int>(procesados => ProgresoActual = Math.Max(ProgresoActual, procesados));

        ReintentoLoteResultadoDto? resultado = null;
        Exception? error = null;

        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _fiscalService.ReintentarLoteAsync(idActor, ids, progreso, token), token),
            r => resultado = r,
            ex => error = ex,
            cancelacion.Token);

        _cancelacionLote = null;
        EstaReintentando = false;
        IsBusy = _carga.EnCurso;

        if (error is not null)
        {
            InformarErrorDeLote(error);
            await CargarComprobantesAsync();
        }
        else if (resultado is null)
        {
            // Cancelado: el servicio no devuelve un parcial, pero cada comprobante ya procesado quedó guardado
            await CargarComprobantesAsync();
            MostrarAviso(
                "Se canceló el reintento. Los comprobantes que ya se habían procesado quedaron guardados: la lista se actualizó.",
                NivelAvisoConsola.Advertencia);
        }
        else
        {
            AplicarResultadoDelLote(resultado);
        }
    }

    private bool PuedeCancelarLote()
    {
        return EstaReintentando;
    }

    /// <summary>Corta el lote entre un comprobante y el siguiente; el que está en curso termina.</summary>
    [RelayCommand(CanExecute = nameof(PuedeCancelarLote))]
    private void CancelarLote()
    {
        _cancelacionLote?.Cancel();
    }

    private void AplicarResultadoDelLote(ReintentoLoteResultadoDto resultado)
    {
        foreach (var actualizado in resultado.ComprobantesActualizados)
        {
            Comprobantes.FirstOrDefault(f => f.IdComprobante == actualizado.IdComprobante)?.Actualizar(actualizado);
        }

        SeleccionarTodos = false;
        ActualizarEstadoSeleccion();

        var nivel = resultado.TotalRechazados > 0 || resultado.TotalSinResolver > 0
            ? NivelAvisoConsola.Advertencia
            : NivelAvisoConsola.Exito;
        MostrarAviso(ResumenDelLote(resultado), nivel);
    }

    /// <summary>Texto del resumen: cuántos se procesaron y cómo terminó cada grupo.</summary>
    internal static string ResumenDelLote(ReintentoLoteResultadoDto resultado)
    {
        if (resultado.TotalProcesados == 0)
        {
            return "No había comprobantes para procesar: ya estaban autorizados o dejaron de existir.";
        }

        var partes = new List<string>();
        if (resultado.TotalAutorizados > 0)
        {
            partes.Add(Plural(resultado.TotalAutorizados, "autorizado", "autorizados"));
        }

        if (resultado.TotalRechazados > 0)
        {
            partes.Add(Plural(resultado.TotalRechazados, "rechazado", "rechazados"));
        }

        if (resultado.TotalSinResolver > 0)
        {
            partes.Add(Plural(resultado.TotalSinResolver, "quedó sin resolver", "quedaron sin resolver") + " por una falla de comunicación con ARCA");
        }

        var procesados = Plural(resultado.TotalProcesados, "comprobante procesado", "comprobantes procesados");
        return $"{procesados}: {string.Join(", ", partes)}.";
    }

    private static string Plural(int cantidad, string singular, string plural)
    {
        return $"{cantidad} {(cantidad == 1 ? singular : plural)}";
    }

    private void InformarErrorDeLote(Exception ex)
    {
        if (ex is DomainException dominio)
        {
            MostrarAviso(dominio.Message, NivelAvisoConsola.Error);
            return;
        }

        _logger.LogError(ex, "Error inesperado en el reintento en lote de comprobantes");
        MostrarAviso("No se pudo completar el reintento. El detalle quedó registrado en el log.", NivelAvisoConsola.Error);
    }

    // ------------------------------------------------------------------ //
    // Reimpresión                                                         //
    // ------------------------------------------------------------------ //

    /// <summary>Reimprime la factura de una fila ya autorizada (el ticket sale con CAE y QR).</summary>
    [RelayCommand]
    private async Task ReimprimirAsync(ComprobanteFiscalFila? fila)
    {
        if (fila is null || !fila.PuedeReimprimir)
        {
            return;
        }

        TextoAviso = null;
        IsBusy = true;
        try
        {
            await EjecutarEnAccesoAsync(token => fila.IdLiquidacion is int idLiquidacion
                ? _liquidacionService.ReimprimirAsync(idLiquidacion, token)
                : _ventaService.ReimprimirTicketAsync(fila.IdVenta!.Value, token));
            MostrarAviso($"Se envió la factura {fila.NumeroTexto} ({fila.OrigenTexto}) a la impresora de tickets.", NivelAvisoConsola.Exito);
        }
        catch (DomainException dominio)
        {
            MostrarAviso(dominio.Message, NivelAvisoConsola.Error);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al reimprimir el ticket del comprobante {IdComprobante}", fila.IdComprobante);
            MostrarAviso("No se pudo reimprimir el ticket. Revise la impresora; el detalle quedó registrado en el log.", NivelAvisoConsola.Error);
        }
        finally
        {
            IsBusy = _carga.EnCurso;
        }
    }

    /// <summary>Abre la pantalla Ventas buscando la venta del comprobante (IU-15), o Clientes si es de una liquidación (RF-39).</summary>
    [RelayCommand]
    private void VerVenta(ComprobanteFiscalFila? fila)
    {
        if (fila is null)
        {
            return;
        }

        if (fila.IdVenta is int idVenta)
        {
            _navigationService?.NavigateTo<VentasView>(vista => vista.ViewModel.FiltrarPorNumeroVenta(idVenta));
            return;
        }

        // Las liquidaciones se consultan desde el cliente, en Clientes.
        _navigationService?.NavigateTo<ClientesView>(vista => vista.ViewModel.TextoBusqueda = fila.ClienteTexto);
    }

    private async Task EjecutarEnAccesoAsync(Func<CancellationToken, Task> operacion)
    {
        Exception? error = null;

        await _carga.EjecutarOperacionAsync(
            async token =>
            {
                await Task.Run(() => operacion(token), token);
                return true;
            },
            _ => { },
            ex => error = ex);

        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    /// <summary>Lo invoca el scope de la pantalla al salir de ella: cancela lo pendiente, incluido un lote en curso.</summary>
    public void Dispose()
    {
        _cancelacionLote?.Cancel();
        _carga.Dispose();
        GC.SuppressFinalize(this);
    }
}
