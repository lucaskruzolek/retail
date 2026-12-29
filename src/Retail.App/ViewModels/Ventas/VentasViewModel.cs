using System.Collections.ObjectModel;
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
using Retail.App.Views.Pages;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ventas;

/// <summary>
/// Pantalla Ventas (IU-15, RF-31 a RF-33): grilla paginada en SQL de las ventas con su estado fiscal y las acciones de cada
/// fila (facturar después, descargar la factura en PDF, reimprimir el ticket y verla en la Consola fiscal).
/// <para>
/// El alcance por rol lo decide Aplicación (VF-13): el Gerente consulta con los filtros que elija y el Cajero solo ve las
/// ventas del turno abierto de su terminal. Esta clase solo oculta lo que el rol no puede usar (el filtro de fechas); no
/// es la defensa. Todo acceso a datos corre fuera del hilo de UI y en la fila de accesos de la pantalla (Ley 4, H-19).
/// </para>
/// </summary>
public partial class VentasViewModel : ObservableObject, IDisposable
{
    // Marca interna de ElegirReceptorAsync: "el receptor es el cliente de la venta". Un id de cliente real nunca es 0.
    private const int ReceptorDeLaVenta = 0;

    private static readonly TimeSpan EsperaBusqueda = TimeSpan.FromMilliseconds(250);
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    private readonly IVentaConsultaService _consultaService;
    private readonly IFiscalService _fiscalService;
    private readonly IVentaService _ventaService;
    private readonly IConfiguracionComercialService _configuracionService;
    private readonly IExportadorFacturaPdf _exportadorFactura;
    private readonly ICurrentUserSession _sesion;
    private readonly IVentaDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly ILogger<VentasViewModel> _logger;
    private readonly CargaSerializada _carga;

    private bool _facturacionActiva;
    private bool _huboRespuesta;
    private bool _paginaFueraDeRango;

    // Mientras la pantalla se preconfigura desde afuera (Caja o Consola) los cambios de filtro no disparan consultas: la
    // vista consulta una sola vez al mostrarse.
    private bool _preconfigurando;

    public VentasViewModel(
        IVentaConsultaService consultaService,
        IFiscalService fiscalService,
        IVentaService ventaService,
        IConfiguracionComercialService configuracionService,
        IExportadorFacturaPdf exportadorFactura,
        ICurrentUserSession sesion,
        IVentaDialogService dialogService,
        INavigationService navigationService,
        TimeProvider reloj,
        ILogger<VentasViewModel>? logger = null)
    {
        _consultaService = consultaService ?? throw new ArgumentNullException(nameof(consultaService));
        _fiscalService = fiscalService ?? throw new ArgumentNullException(nameof(fiscalService));
        _ventaService = ventaService ?? throw new ArgumentNullException(nameof(ventaService));
        _configuracionService = configuracionService ?? throw new ArgumentNullException(nameof(configuracionService));
        _exportadorFactura = exportadorFactura ?? throw new ArgumentNullException(nameof(exportadorFactura));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        ArgumentNullException.ThrowIfNull(reloj);
        _logger = logger ?? NullLogger<VentasViewModel>.Instance;
        _carga = new CargaSerializada(_logger);

        FiltroFecha = new FiltroFechaColumnaViewModel("Fecha", reloj);
        FiltroEstado.CargarOpciones(
        [
            new OpcionFiltroColumna((int)EstadoFiscalVentaEnum.NoFacturada, "No facturada"),
            new OpcionFiltroColumna((int)EstadoFiscalVentaEnum.Pendiente, "Pendiente de emisión"),
            new OpcionFiltroColumna((int)EstadoFiscalVentaEnum.Incierta, "Incierta"),
            new OpcionFiltroColumna((int)EstadoFiscalVentaEnum.Rechazada, "Rechazada"),
            new OpcionFiltroColumna((int)EstadoFiscalVentaEnum.Autorizada, "Autorizada")
        ]);
        FiltroEstado.Aplicado += AlAplicarFiltro;
        FiltroFecha.Aplicado += AlAplicarFiltro;
        Ventas.CollectionChanged += (_, _) => OnPropertyChanged(nameof(EstaVacio));
    }

    // ------------------------------------------------------------------ //
    // Grilla, filtros y paginación                                        //
    // ------------------------------------------------------------------ //

    public ObservableCollection<VentaFilaViewModel> Ventas { get; } = new();

    /// <summary>Filtro de la columna Estado fiscal: sin casillas marcadas lista todos los estados (incluida "No facturada").</summary>
    public FiltroColumnaViewModel FiltroEstado { get; } = new("Estado fiscal");

    /// <summary>Filtro de la columna Fecha: solo lo ofrece la pantalla al Gerente (VF-13).</summary>
    public FiltroFechaColumnaViewModel FiltroFecha { get; }

    /// <summary>Búsqueda por número de venta. Un texto que no es un número se ignora.</summary>
    [ObservableProperty]
    private string _textoBusqueda = string.Empty;

    /// <summary>Turno al que se acotó la pantalla desde Caja (<see cref="FiltrarPorTurno"/>), o <c>null</c>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarAlcance))]
    [NotifyPropertyChangedFor(nameof(TextoAlcance))]
    [NotifyPropertyChangedFor(nameof(PuedeQuitarTurno))]
    [NotifyPropertyChangedFor(nameof(HayFiltrosActivos))]
    private int? _idTurno;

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

    public IReadOnlyList<int> TamanosPaginaDisponibles { get; } = OpcionesPaginacion.Tamanos;

    public bool PuedeRetrocederPagina => PaginaActual > 1;

    public bool PuedeAvanzarPagina => PaginaActual < TotalPaginas;

    // ------------------------------------------------------------------ //
    // Rol                                                                 //
    // ------------------------------------------------------------------ //

    public bool EsGerente => _sesion.EsGerente;

    /// <summary>Solo el Gerente elige fechas: el Cajero ve el turno abierto (VF-13). La regla real la aplica Aplicación.</summary>
    public bool PuedeFiltrarPorFecha => EsGerente;

    /// <summary>Hay una línea que dice qué ventas se están viendo: el turno abierto del Cajero o el turno elegido desde Caja.</summary>
    public bool MostrarAlcance => !EsGerente || IdTurno is not null;

    public string TextoAlcance => !EsGerente
        ? "Ventas del turno abierto"
        : IdTurno is int turno ? $"Ventas del turno {turno.ToString(CulturaArgentina)}" : string.Empty;

    public bool PuedeQuitarTurno => EsGerente && IdTurno is not null;

    public bool HayFiltrosActivos =>
        !string.IsNullOrWhiteSpace(TextoBusqueda)
        || FiltroEstado.HayFiltroActivo
        || (EsGerente && (FiltroFecha.HayFiltroActivo || IdTurno is not null));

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

    public bool TieneMensajeError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>La consulta terminó sin errores y no devolvió filas: se muestra el estado vacío.</summary>
    public bool EstaVacio => _huboRespuesta && !IsBusy && !TieneMensajeError && Ventas.Count == 0;

    public string TextoVacio => HayFiltrosActivos
        ? "Ninguna venta coincide con los filtros."
        : EsGerente ? "Todavía no hay ventas registradas." : "No hay ventas en el turno abierto.";

    public string DetalleVacio => HayFiltrosActivos
        ? "Quite algún filtro para ver más ventas."
        : EsGerente ? "Las ventas aparecen acá apenas se cobran." : "Si todavía no abrió un turno de caja, ábralo en Caja y turnos.";

    // ------------------------------------------------------------------ //
    // Preconfiguración desde otras pantallas                              //
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Acota la pantalla a un turno de caja (el enlace "Ver ventas del turno" de Caja). No consulta: la vista lo hace al
    /// mostrarse. El Cajero siempre queda limitado a su turno abierto, tanto acá como en el servicio (VF-13).
    /// </summary>
    public void FiltrarPorTurno(int idTurno)
    {
        IdTurno = idTurno;
    }

    /// <summary>Deja la pantalla buscando una venta puntual (el enlace "Ver venta" de la Consola fiscal). No consulta.</summary>
    public void FiltrarPorNumeroVenta(int idVenta)
    {
        _preconfigurando = true;
        try
        {
            TextoBusqueda = idVenta.ToString(CulturaArgentina);
        }
        finally
        {
            _preconfigurando = false;
        }
    }

    /// <summary>Arma la consulta con los filtros vigentes. El Cajero no manda fechas: no las puede elegir.</summary>
    public ConsultaVentasDto ArmarConsulta()
    {
        var conFechas = EsGerente;

        return new ConsultaVentasDto
        {
            Pagina = PaginaActual,
            TamanoPagina = TamanoPagina,
            IdTurno = IdTurno,
            Desde = conFechas && FiltroFecha.DesdeAplicado is { } desde ? DateOnly.FromDateTime(desde) : null,
            Hasta = conFechas && FiltroFecha.HastaAplicado is { } hasta ? DateOnly.FromDateTime(hasta) : null,
            Estados = FiltroEstado.IdsAplicados.Select(id => (EstadoFiscalVentaEnum)id).ToList(),
            NumeroVenta = int.TryParse(TextoBusqueda.Trim(), NumberStyles.None, CulturaArgentina, out var numero) && numero > 0 ? numero : null
        };
    }

    // ------------------------------------------------------------------ //
    // Carga                                                               //
    // ------------------------------------------------------------------ //

    /// <summary>Lee si la facturación está activa y carga la primera página. La invoca la vista al mostrarse.</summary>
    public async Task InicializarAsync()
    {
        await _carga.EjecutarOperacionAsync(
            token => Task.Run(() => _configuracionService.ObtenerDatosFiscalesAsync(token), token),
            datos => _facturacionActiva = datos?.FacturacionActiva ?? false,
            ex => _logger.LogWarning(ex, "No se pudo leer si la facturación está activa: {Mensaje}", ex.Message));

        PaginaActual = 1;
        await CargarVentasAsync();
    }

    /// <summary>
    /// Consulta la página actual con los filtros vigentes (Ley 8: filtra y pagina SQL Server). <paramref name="espera"/> es
    /// un debounce: si llega otra consulta antes de que venza, esta ni siquiera se ejecuta.
    /// </summary>
    public async Task CargarVentasAsync(TimeSpan espera = default, CancellationToken cancellationToken = default)
    {
        var idActor = _sesion.IdUsuario ?? 0;
        var consulta = ArmarConsulta();

        IsBusy = true;
        MensajeError = null;

        await _carga.EjecutarAsync(
            token => Task.Run(() => _consultaService.ListarAsync(idActor, consulta, token), token),
            MostrarVentas,
            ex =>
            {
                _logger.LogError(ex, "Error al cargar las ventas");
                MensajeError = "No se pudieron cargar las ventas.";
            },
            espera,
            cancellationToken);

        IsBusy = _carga.EnCurso;

        if (_paginaFueraDeRango)
        {
            _paginaFueraDeRango = false;
            PaginaActual = TotalPaginas;
            await CargarVentasAsync(cancellationToken: cancellationToken);
        }
    }

    [RelayCommand]
    private Task RecargarAsync()
    {
        return CargarVentasAsync();
    }

    private void MostrarVentas(VentasPaginadasDto resultado)
    {
        Ventas.Clear();
        foreach (var venta in resultado.Items)
        {
            Ventas.Add(new VentaFilaViewModel(venta, _facturacionActiva, EsGerente));
        }

        TotalRegistros = resultado.Total;
        var tamano = Math.Max(1, resultado.TamanoPagina);
        TotalPaginas = Math.Max(1, (int)Math.Ceiling(resultado.Total / (double)tamano));
        _huboRespuesta = true;

        // La página pedida ya no existe (cambió el total entre consultas): hay que retroceder
        _paginaFueraDeRango = resultado.Items.Count == 0 && PaginaActual > TotalPaginas;

        OnPropertyChanged(nameof(PuedeAvanzarPagina));
        OnPropertyChanged(nameof(EstaVacio));
        OnPropertyChanged(nameof(TextoVacio));
        OnPropertyChanged(nameof(DetalleVacio));
    }

    partial void OnTextoBusquedaChanged(string value)
    {
        ActualizarEstadoFiltros();
        if (!_preconfigurando)
        {
            RecargarDesdePrimeraPagina(EsperaBusqueda);
        }
    }

    partial void OnIdTurnoChanged(int? value)
    {
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
    }

    partial void OnTamanoPaginaChanged(int value)
    {
        RecargarDesdePrimeraPagina(TimeSpan.Zero);
    }

    private void AlAplicarFiltro(object? sender, EventArgs e)
    {
        ActualizarEstadoFiltros();
        RecargarDesdePrimeraPagina(TimeSpan.Zero);
    }

    /// <summary>Quita todos los filtros sin avisar por sus eventos (consultarían varias veces) y consulta una sola vez.</summary>
    [RelayCommand(CanExecute = nameof(HayFiltrosActivos))]
    public void LimpiarFiltros()
    {
        _preconfigurando = true;
        try
        {
            TextoBusqueda = string.Empty;
        }
        finally
        {
            _preconfigurando = false;
        }

        FiltroEstado.QuitarFiltro();
        FiltroFecha.QuitarFiltro();
        IdTurno = null;
        ActualizarEstadoFiltros();
        RecargarDesdePrimeraPagina(TimeSpan.Zero);
    }

    /// <summary>Quita el acotado a un turno (solo Gerente) y vuelve a consultar.</summary>
    [RelayCommand]
    private void QuitarFiltroTurno()
    {
        if (!PuedeQuitarTurno)
        {
            return;
        }

        IdTurno = null;
        ActualizarEstadoFiltros();
        RecargarDesdePrimeraPagina(TimeSpan.Zero);
    }

    private void ActualizarEstadoFiltros()
    {
        OnPropertyChanged(nameof(HayFiltrosActivos));
        OnPropertyChanged(nameof(TextoVacio));
        OnPropertyChanged(nameof(DetalleVacio));
        LimpiarFiltrosCommand.NotifyCanExecuteChanged();
    }

    private void RecargarDesdePrimeraPagina(TimeSpan espera)
    {
        PaginaActual = 1;
        _ = CargarVentasAsync(espera);
    }

    [RelayCommand]
    public async Task PrimeraPaginaAsync()
    {
        if (PaginaActual != 1)
        {
            PaginaActual = 1;
            await CargarVentasAsync();
        }
    }

    [RelayCommand]
    public async Task PaginaAnteriorAsync()
    {
        if (PuedeRetrocederPagina)
        {
            PaginaActual--;
            await CargarVentasAsync();
        }
    }

    [RelayCommand]
    public async Task PaginaSiguienteAsync()
    {
        if (PuedeAvanzarPagina)
        {
            PaginaActual++;
            await CargarVentasAsync();
        }
    }

    [RelayCommand]
    public async Task UltimaPaginaAsync()
    {
        if (PaginaActual != TotalPaginas)
        {
            PaginaActual = TotalPaginas;
            await CargarVentasAsync();
        }
    }

    /// <summary>Va a una página puntual (los números de la barra de paginación); fuera de rango no hace nada.</summary>
    [RelayCommand]
    public async Task IrAPaginaAsync(int pagina)
    {
        if (pagina >= 1 && pagina <= TotalPaginas && pagina != PaginaActual)
        {
            PaginaActual = pagina;
            await CargarVentasAsync();
        }
    }

    // ------------------------------------------------------------------ //
    // Acciones de fila                                                    //
    // ------------------------------------------------------------------ //

    /// <summary>
    /// Factura una venta que quedó sin comprobante (RF-32, VF-07). El receptor es el cliente de la venta, salvo que el
    /// usuario elija otro (VF-08). Con los diálogos que ya existen, el cambio de receptor se resuelve en dos preguntas
    /// de sí o no: la primera ofrece emitir la factura al cliente de la venta (el caso habitual, un solo clic) y, si el
    /// usuario responde que no, la segunda ofrece elegir otro cliente con el selector de clientes del POS. El selector
    /// no distingue "Consumidor Final" de "Cancelar" (ambos devuelven <c>null</c>): sin cliente elegido no se factura.
    /// </summary>
    [RelayCommand]
    private async Task FacturarAsync(VentaFilaViewModel? fila)
    {
        if (fila is null || !fila.PuedeFacturar)
        {
            return;
        }

        if (_sesion.IdUsuario is not int idActor)
        {
            _dialogService.MostrarAlerta("Sesión incompleta", "No se pudo identificar el usuario de la sesión. Vuelva a iniciar sesión.");
            return;
        }

        var receptor = await ElegirReceptorAsync(fila);
        if (receptor is null)
        {
            return;
        }

        // Si el receptor es el cliente de la venta se manda null: Aplicación lo toma de la venta
        int? idClienteReceptor = receptor.Value == ReceptorDeLaVenta ? null : receptor.Value;

        IsBusy = true;
        try
        {
            var (completado, comprobante) = await _carga.EjecutarEnFilaAsync(
                token => _fiscalService.FacturarVentaAsync(idActor, fila.IdVenta, idClienteReceptor, token));
            if (!completado)
            {
                return;
            }

            if (comprobante is { Estado: EstadoComprobanteFiscalEnum.Autorizado })
            {
                _dialogService.MostrarAviso(
                    $"La venta {fila.VentaTexto} se facturó: {TipoYNumero(comprobante)}.\nCAE {comprobante.Cae}.",
                    TipoAvisoFlotanteEnum.Exito, TimeSpan.FromSeconds(8));
            }
            else
            {
                _dialogService.MostrarAlerta(
                    "Factura pendiente",
                    $"La venta {fila.VentaTexto} quedó con la factura pendiente; se resuelve desde la Consola fiscal.");
            }
        }
        catch (Exception ex)
        {
            ManejarError(ex, "No se pudo facturar la venta");
        }
        finally
        {
            IsBusy = _carga.EnCurso;
        }

        // Haya salido bien o no, la grilla tiene que mostrar lo que hay en la base (otra terminal pudo facturarla antes)
        await CargarVentasAsync();
    }

    /// <summary>Devuelve el receptor elegido (<see cref="ReceptorDeLaVenta"/> o un id de cliente), o <c>null</c> si se cancela.</summary>
    private async Task<int?> ElegirReceptorAsync(VentaFilaViewModel fila)
    {
        var total = fila.Total.ToString("C2", CulturaArgentina);
        var emitir = _dialogService.Confirmar(
            $"Facturar la venta {fila.VentaTexto}",
            $"Se emitirá la factura de {total} a nombre de «{fila.Cliente}».\n\nSí: emitir la factura.\nNo: no emitirla ahora (podrá elegir otro cliente).");
        if (emitir)
        {
            return ReceptorDeLaVenta;
        }

        var otro = _dialogService.Confirmar(
            $"Facturar la venta {fila.VentaTexto}",
            "¿Desea que la factura salga a nombre de otro cliente?");
        if (!otro)
        {
            return null;
        }

        var elegido = await _dialogService.MostrarSeleccionarClienteModalAsync(null);

        return elegido?.IdCliente;
    }

    private static string TipoYNumero(ComprobanteFiscalDto comprobante)
    {
        var tipo = comprobante.TipoComprobante switch
        {
            TipoComprobanteFiscalEnum.FacturaA => "Factura A",
            TipoComprobanteFiscalEnum.FacturaB => "Factura B",
            TipoComprobanteFiscalEnum.FacturaC => "Factura C",
            _ => "Factura"
        };

        return comprobante.NumeroFormateado is { } numero ? $"{tipo} {numero}" : tipo;
    }

    /// <summary>
    /// Guarda la factura de una venta autorizada en PDF (RF-33). Primero se leen los datos (si faltan los del emisor, el
    /// servicio lo dice antes de pedir una ruta) y después se elige dónde guardar; el archivo se escribe fuera del hilo de UI.
    /// </summary>
    [RelayCommand]
    private async Task DescargarFacturaAsync(VentaFilaViewModel? fila)
    {
        if (fila is null || !fila.PuedeDescargarFactura)
        {
            return;
        }

        if (_sesion.IdUsuario is not int idActor)
        {
            _dialogService.MostrarAlerta("Sesión incompleta", "No se pudo identificar el usuario de la sesión. Vuelva a iniciar sesión.");
            return;
        }

        IsBusy = true;
        try
        {
            var (completado, factura) = await _carga.EjecutarEnFilaAsync(
                token => fila.IdLiquidacion is int idLiquidacion
                    ? _fiscalService.ObtenerFacturaPdfDeLiquidacionAsync(idActor, idLiquidacion, token)
                    : _fiscalService.ObtenerFacturaPdfAsync(idActor, fila.IdVenta, token));
            if (!completado)
            {
                return;
            }

            var ruta = _dialogService.ElegirRutaFacturaPdf(fila.NombreArchivoFactura);
            if (ruta is null)
            {
                return;
            }

            await Task.Run(() => _exportadorFactura.ExportarAsync(factura, ruta));
            _dialogService.MostrarAviso($"La factura se guardó en {ruta}", TipoAvisoFlotanteEnum.Exito, TimeSpan.FromSeconds(10));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo guardar la factura de la venta {IdVenta}: {Mensaje}", fila.IdVenta, ex.Message);
            _dialogService.MostrarAlerta(
                "No se pudo guardar la factura",
                $"No se pudo guardar el archivo: {ex.Message}\n\nCierre el archivo si está abierto en otra aplicación o elija otra carpeta.");
        }
        catch (Exception ex)
        {
            ManejarError(ex, "No se pudo descargar la factura");
        }
        finally
        {
            IsBusy = _carga.EnCurso;
        }
    }

    /// <summary>Reimprime el ticket de la venta con su estado fiscal actual (RF-18): sale como factura si está autorizada.</summary>
    [RelayCommand]
    private async Task ReimprimirTicketAsync(VentaFilaViewModel? fila)
    {
        if (fila is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var completado = await _carga.EjecutarOperacionEnFilaAsync(token => _ventaService.ReimprimirTicketAsync(fila.IdVenta, token));
            if (completado)
            {
                _dialogService.MostrarAviso(
                    $"Se envió el ticket de la venta {fila.VentaTexto} a la impresora.",
                    TipoAvisoFlotanteEnum.Exito);
            }
        }
        catch (Exception ex)
        {
            ManejarError(ex, "No se pudo reimprimir el ticket");
        }
        finally
        {
            IsBusy = _carga.EnCurso;
        }
    }

    /// <summary>Abre la Consola fiscal, donde se reintentan las facturas que ARCA no autorizó (solo Gerente).</summary>
    [RelayCommand]
    private void VerEnConsola(VentaFilaViewModel? fila)
    {
        if (fila is null || !fila.PuedeVerEnConsola)
        {
            return;
        }

        _navigationService.NavigateTo<ConsolaFiscalView>();
    }

    /// <summary>Traduce cada error a lo que el usuario necesita saber; el orden importa (los de dominio se parecen).</summary>
    private void ManejarError(Exception ex, string titulo)
    {
        switch (ex)
        {
            case ValidationException validacion:
                _dialogService.MostrarAlerta(titulo, string.Join("\n", validacion.Errors.Select(e => e.ErrorMessage).Distinct()));
                break;

            case ReceptorNoIdentificadoException receptor:
                // FE-20: el total alcanza el tope de Consumidor Final anónimo; hay que elegir un cliente identificado
                _dialogService.MostrarAlerta(
                    "Identifique al cliente",
                    string.Create(
                        CulturaArgentina,
                        $"El total ({receptor.Total:C2}) alcanza el tope de {receptor.Tope:C2} para facturar a un Consumidor Final sin identificar. ") +
                    "Vuelva a facturar y elija un cliente con DNI, CUIL o CUIT.");
                break;

            case TerminalSinPuntoVentaException terminal:
                // FE-10: error de configuración, no de red
                _dialogService.MostrarAlerta(
                    "Terminal sin punto de venta",
                    $"La terminal {terminal.NombreTerminal} no tiene punto de venta fiscal asignado. " +
                    "Un Gerente debe asignarlo en Ajustes > Facturación electrónica.");
                break;

            case DomainException dominio:
                // Incluye OperacionNoAutorizadaException (VF-13) y "Complete los datos del emisor en Ajustes" (VF-15)
                _dialogService.MostrarAlerta(titulo, dominio.Message);
                break;

            default:
                _logger.LogError(ex, "Error inesperado en la pantalla Ventas: {Mensaje}", ex.Message);
                _dialogService.MostrarError(
                    "Error inesperado",
                    "No se pudo completar la operación. El detalle quedó registrado en el log.");
                break;
        }
    }

    /// <summary>Lo invoca el scope de la pantalla al salir de ella: cancela lo pendiente (H-19).</summary>
    public void Dispose()
    {
        _carga.Dispose();
        GC.SuppressFinalize(this);
    }
}
