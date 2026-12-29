using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.ViewModels.Listas;
using Retail.App.ViewModels.Presupuestos;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Caja;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.DTOs.Listas;
using Retail.Application.DTOs.Presupuestos;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ventas;

/// <summary>
/// ViewModel principal para el Punto de Venta (POS) y terminal de mostrador (RF-09, RF-10, RNF-01).
/// Orquesta el SearchBar unificado con popup predictivo, la grilla del ticket contable,
/// atajos F1 a F12 y el despacho hacia el checkout multimedio.
/// </summary>
public partial class PosViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    private readonly IVentaService _ventaService;
    private readonly ICajaService _cajaService;
    private readonly IInventarioService _inventarioService;
    private readonly ICurrentUserSession _session;
    private readonly IVentaDialogService _dialogService;
    private readonly ICajaDialogService _cajaDialogService;
    private readonly IPresupuestoService _presupuestoService;
    private readonly IPresupuestoDialogService _presupuestoDialogService;
    private readonly IClienteService _clienteService;
    private readonly IListaService _listaService;
    private readonly IListaDialogService _listaDialogService;
    private readonly IEstadoMantenimiento _estadoMantenimiento;
    private readonly IConfiguracionComercialService? _configuracionComercial;
    private readonly ILogger<PosViewModel> _logger;
    private readonly IAvisoFlotanteService _avisos;
    private readonly ISincronizacionNube? _nube;

    private static readonly TimeSpan EsperaBusqueda = TimeSpan.FromMilliseconds(180);

    // Todos los accesos a datos del mostrador (búsqueda predictiva, artículo escaneado y estado de la caja)
    // pasan por esta fila: nunca usan el DbContext de la pantalla al mismo tiempo y se cancelan al salir (H-19).
    private readonly CargaSerializada _accesoDatos;

    [ObservableProperty]
    private string _textoBusqueda = string.Empty;

    [ObservableProperty]
    private bool _mostrarPopupBusqueda;

    [ObservableProperty]
    private int _indiceResultadoSeleccionado = -1;

    [ObservableProperty]
    private ClienteDto? _cliente;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCobrar))]
    [NotifyPropertyChangedFor(nameof(TituloAvisoCaja))]
    [NotifyPropertyChangedFor(nameof(DetalleAvisoCaja))]
    private TurnoCajaDto? _turnoActivo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCobrar))]
    [NotifyPropertyChangedFor(nameof(MostrarAvisoCajaCerrada))]
    private bool _cajaAbierta;

    /// <summary>
    /// La terminal tiene un turno abierto que pertenece a otro cajero (turno "pausado"). Solo el dueño del turno puede
    /// vender y cobrar con él, así que el mostrador queda bloqueado hasta que lo cierre su dueño o un Gerente (MT-14).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeAbrirCaja))]
    [NotifyPropertyChangedFor(nameof(TituloAvisoCaja))]
    [NotifyPropertyChangedFor(nameof(DetalleAvisoCaja))]
    private bool _turnoAjeno;

    /// <summary>
    /// Ya se consultó el estado de la caja. Hasta entonces CajaAbierta vale false sin que se sepa si está cerrada: el
    /// aviso esperaría a la respuesta en lugar de aparecer y desaparecer al abrir la pantalla.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarAvisoCajaCerrada))]
    private bool _estadoCajaVerificado;

    /// <summary>
    /// Descuento sobre la compra entera (RF-38), o <c>null</c>. Se aplica sobre el subtotal ya descontado por línea (DC-03).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Descuento))]
    [NotifyPropertyChangedFor(nameof(DescuentoFormateado))]
    [NotifyPropertyChangedFor(nameof(Total))]
    [NotifyPropertyChangedFor(nameof(TotalFormateado))]
    private DescuentoDto? _descuentoGeneral;

    [ObservableProperty]
    private ItemVentaPosViewModel? _itemSeleccionado;

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>
    /// Leyenda del cobro en curso, o vacía. Primero "Registrando venta…" y, si la espera supera
    /// <see cref="EsperaTextoAutorizacion"/>, "Autorizando con ARCA…" (FE-11): el ViewModel no sabe de antemano si la
    /// facturación está activa, pero si el servidor tarda es porque está esperando a ARCA. No usa el círculo de carga del
    /// encabezado (R12 lo reserva sin leyenda): es un renglón fijo bajo el total, para que aparecer no mueva nada.
    /// </summary>
    [ObservableProperty]
    private string _textoCobroEnCurso = string.Empty;

    /// <summary>Espera tras la cual el cobro en curso pasa a decir "Autorizando con ARCA…".</summary>
    public TimeSpan EsperaTextoAutorizacion { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Presupuesto del que viene el ticket (RF-12), o <c>null</c> si es una venta común. Con un presupuesto cargado el cobro
    /// manda su número al servidor y "Guardar como presupuesto" se deshabilita: un presupuesto no se vuelve a presupuestar.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TienePresupuestoCargado))]
    [NotifyPropertyChangedFor(nameof(PuedeLimpiar))]
    [NotifyCanExecuteChangedFor(nameof(GuardarComoPresupuestoCommand))]
    private PresupuestoCargado? _presupuestoCargado;

    /// <summary>
    /// Lista de artículos de la que viene el ticket (RF-30), o <c>null</c>. Es solo trazabilidad: el cobro manda su número
    /// como <c>IdListaOrigen</c> (L-09) y la venta es común, a precio de catálogo (L-08). Nunca coexiste con un presupuesto
    /// cargado (L-15, L-21).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneListaCargada))]
    [NotifyPropertyChangedFor(nameof(PuedeLimpiar))]
    private ListaCargada? _listaCargada;

    public ObservableCollection<ResultadoBusquedaViewModel> ResultadosBusqueda { get; } = new();

    public ObservableCollection<ItemVentaPosViewModel> Items { get; } = new();

    public string ClienteNombre => Cliente?.RazonSocialONombre ?? "Consumidor Final";

    public string ClienteDocumento => Cliente != null
        ? Cliente.TextoDocumento
        : "Sin registrar";

    public bool ClienteTieneCtaCte => Cliente is { TieneCuentaCorriente: true };

    public decimal ClienteCreditoDisponible => Cliente == null
        ? 0m
        : Cliente.CreditoDisponible;

    public string ClienteCreditoDisponibleFormateado => Cliente is { SinLimiteCredito: true }
        ? "Sin límite"
        : ClienteCreditoDisponible.ToString("C2", CulturaArgentina);

    public int CantidadTotalArticulos => Items.Sum(i => i.Cantidad);

    public decimal Subtotal => Items.Sum(i => i.SubtotalItem);

    /// <summary>Importe del descuento general.</summary>
    public decimal Descuento => DescuentoGeneral?.CalcularSobre(Subtotal) ?? 0m;

    /// <summary>Suma de los descuentos de las líneas; <see cref="Subtotal"/> ya es neto de ellos.</summary>
    public decimal DescuentoItems => Items.Sum(i => i.MontoDescuento);

    public bool TieneDescuentoItems => DescuentoItems > 0m;

    public decimal SubtotalBruto => Items.Sum(i => i.ImporteBruto);

    public decimal Total => Subtotal - Descuento;

    public string SubtotalFormateado => Subtotal.ToString("C2", CulturaArgentina);

    public string SubtotalBrutoFormateado => SubtotalBruto.ToString("C2", CulturaArgentina);

    public string DescuentoItemsFormateado => $"-{DescuentoItems.ToString("C2", CulturaArgentina)}";

    public string DescuentoFormateado => Descuento.ToString("C2", CulturaArgentina);

    public string TotalFormateado => Total.ToString("C2", CulturaArgentina);

    public bool PuedeCobrar => Items.Count > 0 && CajaAbierta;

    public bool TieneItems => Items.Count > 0;

    public bool TienePresupuestoCargado => PresupuestoCargado is not null;

    /// <summary>
    /// F8 y su botón: hay algo que vaciar. Un presupuesto cargado cuyas líneas se quitaron todas también cuenta, así el
    /// cajero puede desvincularlo sin tener que agregar un artículo.
    /// </summary>
    public bool PuedeLimpiar => TieneItems || TienePresupuestoCargado || TieneListaCargada;

    public bool TieneListaCargada => ListaCargada is not null;

    /// <summary>F3 → Presupuesto: hay un ticket para presupuestar (venga o no de un presupuesto, PE-15). No exige turno de caja (PS-17).</summary>
    public bool PuedeGuardarComoPresupuesto => TieneItems;

    /// <summary>F3 → Lista: hay artículos para guardar. Sirve también con un presupuesto cargado y sin turno de caja.</summary>
    public bool PuedeGuardarComoLista => TieneItems;

    /// <summary>
    /// La caja está cerrada (RF-13): la vista muestra el aviso con "Abrir caja" y bloquea el buscador, así no se arma un
    /// ticket que después no se puede cobrar.
    /// </summary>
    public bool MostrarAvisoCajaCerrada => EstadoCajaVerificado && !CajaAbierta;

    /// <summary>"Abrir caja" solo se ofrece si la terminal no tiene un turno ajeno: abrir otro fallaría (un turno por terminal).</summary>
    public bool PuedeAbrirCaja => !TurnoAjeno;

    /// <summary>Franja de aviso: hay un mantenimiento programado (MT-12). El cajero debe terminar la venta en curso.</summary>
    public bool MostrarAvisoMantenimiento => _estadoMantenimiento.HayMantenimientoProgramado;

    public string TextoAvisoMantenimiento => _estadoMantenimiento.ProgramadoParaLocal is { } hora
        ? $"Mantenimiento programado a las {hora:HH:mm}. Termine la venta en curso."
        : string.Empty;

    /// <summary>
    /// El estado del mantenimiento puede cambiar desde el hilo del latido: las notificaciones de propiedad de WPF
    /// se resuelven solas en el hilo de la UI, así que alcanza con avisar el cambio.
    /// </summary>
    private void OnMantenimientoCambio()
    {
        OnPropertyChanged(nameof(MostrarAvisoMantenimiento));
        OnPropertyChanged(nameof(TextoAvisoMantenimiento));
    }

    public string TituloAvisoCaja => TurnoAjeno
        ? $"La caja tiene un turno de {TurnoActivo?.NombreUsuario ?? "otro cajero"} sin cerrar"
        : "La caja está cerrada";

    public string DetalleAvisoCaja => TurnoAjeno
        ? "Solo esa persona puede vender; un Gerente puede cerrarlo desde Caja."
        : "Abra la caja para buscar artículos y cobrar.";

    public PosViewModel(
        IVentaService ventaService,
        ICajaService cajaService,
        IInventarioService inventarioService,
        ICurrentUserSession session,
        IVentaDialogService dialogService,
        ICajaDialogService cajaDialogService,
        IPresupuestoService presupuestoService,
        IPresupuestoDialogService presupuestoDialogService,
        IClienteService clienteService,
        IListaService listaService,
        IListaDialogService listaDialogService,
        ILogger<PosViewModel>? logger = null,
        IEstadoMantenimiento? estadoMantenimiento = null,
        IConfiguracionComercialService? configuracionComercial = null,
        IAvisoFlotanteService? avisos = null,
        ISincronizacionNube? nube = null)
    {
        _ventaService = ventaService ?? throw new ArgumentNullException(nameof(ventaService));
        _cajaService = cajaService ?? throw new ArgumentNullException(nameof(cajaService));
        _inventarioService = inventarioService ?? throw new ArgumentNullException(nameof(inventarioService));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _cajaDialogService = cajaDialogService ?? throw new ArgumentNullException(nameof(cajaDialogService));
        _presupuestoService = presupuestoService ?? throw new ArgumentNullException(nameof(presupuestoService));
        _presupuestoDialogService = presupuestoDialogService ?? throw new ArgumentNullException(nameof(presupuestoDialogService));
        _clienteService = clienteService ?? throw new ArgumentNullException(nameof(clienteService));
        _listaService = listaService ?? throw new ArgumentNullException(nameof(listaService));
        _listaDialogService = listaDialogService ?? throw new ArgumentNullException(nameof(listaDialogService));
        _logger = logger ?? NullLogger<PosViewModel>.Instance;
        _avisos = avisos ?? new AvisoFlotanteService();
        _nube = nube;
        _configuracionComercial = configuracionComercial;

        // Sin estado inyectado (pruebas de otras áreas) se asume que no hay mantenimiento programado.
        _estadoMantenimiento = estadoMantenimiento ?? new EstadoMantenimiento();
        _estadoMantenimiento.Cambio += OnMantenimientoCambio;

        // Se crea antes de CargarEstadoCajaAsync, que ya la usa. Con el logger, una búsqueda lenta que se descarta
        // deja una advertencia en el log en lugar de desaparecer sin rastro.
        _accesoDatos = new CargaSerializada(_logger);

        Items.CollectionChanged += OnItemsCollectionChanged;

        _ = CargarEstadoCajaAsync();
    }

    /// <summary>
    /// La cantidad de un ítem ahora también se edita por teclado desde la grilla, sin pasar por los comandos +/-:
    /// el ViewModel escucha a cada ítem del ticket para recalcular los totales ante cualquier cambio de cantidad.
    /// </summary>
    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
        {
            foreach (ItemVentaPosViewModel item in e.OldItems)
            {
                item.PropertyChanged -= OnItemPropertyChanged;
            }
        }

        if (e.NewItems != null)
        {
            foreach (ItemVentaPosViewModel item in e.NewItems)
            {
                item.PropertyChanged += OnItemPropertyChanged;
            }
        }

        // Un descuento de la compra no sobrevive a un ticket vacío: no debe aplicarse a la venta siguiente.
        if (Items.Count == 0)
        {
            DescuentoGeneral = null;
        }

        RecalcularTotales();
    }

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ItemVentaPosViewModel.Cantidad)
            or nameof(ItemVentaPosViewModel.PrecioUnitario)
            or nameof(ItemVentaPosViewModel.Descuento))
        {
            RecalcularTotales();
        }
    }

    partial void OnClienteChanged(ClienteDto? value)
    {
        OnPropertyChanged(nameof(ClienteNombre));
        OnPropertyChanged(nameof(ClienteDocumento));
        OnPropertyChanged(nameof(ClienteTieneCtaCte));
        OnPropertyChanged(nameof(ClienteCreditoDisponible));
        OnPropertyChanged(nameof(ClienteCreditoDisponibleFormateado));
    }

    partial void OnTextoBusquedaChanged(string value)
    {
        // Las marcas valen para el texto con el que se hicieron: un código escaneado encima manda su Enter antes de que
        // llegue la búsqueda nueva y no debe agregar lo que había marcado.
        foreach (var resultado in ResultadosBusqueda)
        {
            resultado.Marcado = false;
        }

        string texto = value.Trim();

        if (texto.Length < 2)
        {
            // Una carga vacía reemplaza a la búsqueda en curso, cuyos resultados ya no corresponden al texto.
            _ = _accesoDatos.EjecutarAsync(
                _ => Task.FromResult<IReadOnlyList<ArticuloVentaDto>>(Array.Empty<ArticuloVentaDto>()),
                MostrarResultadosBusqueda,
                _ => { });
            OcultarResultadosBusqueda();
            return;
        }

        _ = _accesoDatos.EjecutarAsync(
            token => Task.Run(() => BuscarSugerenciasAsync(texto, token), token),
            MostrarResultadosBusqueda,
            ex => _logger.LogError(ex, "Error en la búsqueda predictiva de artículos para mostrador."),
            EsperaBusqueda);
    }

    private async Task<IReadOnlyList<ArticuloVentaDto>> BuscarSugerenciasAsync(string texto, CancellationToken token)
    {
        var lista = new List<ArticuloVentaDto>();

        // Si son dígitos, intentamos código de barras exacto primero
        if (texto.All(char.IsDigit))
        {
            var artCodigo = await _ventaService.BuscarPorCodigoBarrasAsync(texto, token);
            if (artCodigo != null)
            {
                lista.Add(artCodigo);
            }
        }

        // Luego búsqueda predictiva de texto
        var coincidenciasTexto = await _ventaService.BuscarPorTextoAsync(texto, 10, token);
        foreach (var art in coincidenciasTexto)
        {
            if (lista.All(a => a.IdArticulo != art.IdArticulo))
            {
                lista.Add(art);
            }
        }

        return lista;
    }

    private void MostrarResultadosBusqueda(IReadOnlyList<ArticuloVentaDto> lista)
    {
        ResultadosBusqueda.Clear();
        foreach (var item in lista)
        {
            ResultadosBusqueda.Add(new ResultadoBusquedaViewModel(item));
        }

        MostrarPopupBusqueda = ResultadosBusqueda.Count > 0;
        IndiceResultadoSeleccionado = ResultadosBusqueda.Count > 0 ? 0 : -1;
    }

    private void OcultarResultadosBusqueda()
    {
        ResultadosBusqueda.Clear();
        MostrarPopupBusqueda = false;
        IndiceResultadoSeleccionado = -1;
    }

    [RelayCommand]
    public async Task ProcesarEnterAsync()
    {
        // 1. Con casillas marcadas en el popup desplegado, cargar todas, en el orden de la lista
        var marcados = ResultadosBusqueda.Where(r => r.Marcado).Select(r => r.Articulo).ToList();
        if (MostrarPopupBusqueda && marcados.Count > 0)
        {
            LimpiarBuscador();
            foreach (var articulo in marcados)
            {
                AgregarArticuloAlTicket(articulo);
            }

            return;
        }

        // 2. Sin marcas, el ítem resaltado
        if (MostrarPopupBusqueda && IndiceResultadoSeleccionado >= 0 && IndiceResultadoSeleccionado < ResultadosBusqueda.Count)
        {
            var seleccionado = ResultadosBusqueda[IndiceResultadoSeleccionado].Articulo;
            AgregarArticuloAlTicket(seleccionado);
            LimpiarBuscador();
            return;
        }

        // 3. Si se ingresó un valor directo en el campo sin navegar el popup (típico del lector de códigos).
        //    Con el buscador vacío, Enter no hace nada y en particular NO abre el cobro: Enter es la tecla con la que el
        //    lector termina cada código, y un Enter de más seguido de escaneos a ciegas podría cobrar con un monto
        //    absurdo. El cobro queda solo en F12, que el lector nunca envía.
        string entrada = TextoBusqueda.Trim();
        if (string.IsNullOrWhiteSpace(entrada))
        {
            return;
        }

        // Limpiar el buscador reemplaza la búsqueda predictiva en curso; la búsqueda del artículo espera
        // su turno para no usar el DbContext al mismo tiempo que ella (H-19).
        LimpiarBuscador();

        await _accesoDatos.EjecutarOperacionAsync(
            token => Task.Run(() => _ventaService.BuscarArticuloParaVentaAsync(entrada, token), token),
            articulo =>
            {
                if (articulo != null)
                {
                    AgregarArticuloAlTicket(articulo);
                }
                else
                {
                    _dialogService.MostrarAlerta(
                        "Artículo no encontrado",
                        $"No se encontró ningún artículo que coincida con '{entrada}'. Si está inactivo, reactívelo desde Artículos.");
                }
            },
            ex =>
            {
                _logger.LogError(ex, "Error al buscar el artículo ingresado en mostrador: {Entrada}", entrada);
                _dialogService.MostrarError("Error de búsqueda", ex.Message);
            });
    }
    /// <summary>Clic sobre una fila del desplegable: agrega solo ese artículo, haya o no casillas marcadas.</summary>
    [RelayCommand]
    public void AgregarResultado(ResultadoBusquedaViewModel resultado)
    {
        LimpiarBuscador();
        AgregarArticuloAlTicket(resultado.Articulo);
    }

    [RelayCommand]
    public void MoverSeleccionPopupArriba()
    {
        if (ResultadosBusqueda.Count == 0)
        {
            return;
        }

        if (IndiceResultadoSeleccionado > 0)
        {
            IndiceResultadoSeleccionado--;
        }
        else
        {
            IndiceResultadoSeleccionado = ResultadosBusqueda.Count - 1;
        }
    }

    [RelayCommand]
    public void MoverSeleccionPopupAbajo()
    {
        if (ResultadosBusqueda.Count == 0)
        {
            return;
        }

        if (IndiceResultadoSeleccionado < ResultadosBusqueda.Count - 1)
        {
            IndiceResultadoSeleccionado++;
        }
        else
        {
            IndiceResultadoSeleccionado = 0;
        }
    }

    /// <summary>
    /// ↑ y ↓ con el desplegable cerrado: recorren las filas del ticket sin sacarle el foco al buscador, que lo conserva
    /// para seguir escaneando. A diferencia del desplegable no da la vuelta: en los extremos se queda, como una grilla.
    /// Sin fila seleccionada, ↓ elige la primera y ↑ la última.
    /// </summary>
    /// <param name="paso">+1 para bajar, -1 para subir.</param>
    public void MoverSeleccionTicket(int paso)
    {
        if (Items.Count == 0)
        {
            return;
        }

        int actual = ItemSeleccionado is null ? -1 : Items.IndexOf(ItemSeleccionado);
        int destino = actual < 0
            ? (paso > 0 ? 0 : Items.Count - 1)
            : Math.Clamp(actual + paso, 0, Items.Count - 1);

        ItemSeleccionado = Items[destino];
    }

    [RelayCommand]
    public void CerrarPopupBusqueda()
    {
        LimpiarBuscador();
    }

    [RelayCommand]
    public void EliminarItem(ItemVentaPosViewModel? item)
    {
        var target = item ?? ItemSeleccionado;
        if (target == null)
        {
            return;
        }

        Items.Remove(target);
        ReenumerarItems();
        RecalcularTotales();
    }

    [RelayCommand]
    public async Task SeleccionarClienteAsync()
    {
        var nuevoCliente = await _dialogService.MostrarSeleccionarClienteModalAsync(Cliente);
        Cliente = nuevoCliente;
    }

    [RelayCommand]
    public void LimpiarVenta()
    {
        if (!PuedeLimpiar)
        {
            return;
        }

        bool confirma = _dialogService.Confirmar(
            "Cancelar Venta",
            "¿Está seguro de que desea cancelar la venta actual y vaciar el mostrador?");

        if (confirma)
        {
            VaciarTicket();
        }
    }

    [RelayCommand]
    public async Task CobrarVentaAsync()
    {
        // Mantenimiento programado (MT-12): desde el minuto previo no se inician cobros, para que ninguno quede a medias.
        if (_estadoMantenimiento.CobrosBloqueados)
        {
            _dialogService.MostrarAlerta(
                "Mantenimiento en curso",
                "Hay un mantenimiento en curso. No se pueden iniciar cobros; cierre la aplicación.");
            return;
        }

        if (!PuedeCobrar)
        {
            if (TurnoAjeno)
            {
                _dialogService.MostrarAlerta("Turno de otro cajero", $"{TituloAvisoCaja}. {DetalleAvisoCaja}");
            }
            else if (!CajaAbierta)
            {
                _dialogService.MostrarAlerta(
                    "Caja Cerrada",
                    "El turno de caja se encuentra cerrado. Debe realizar la apertura para habilitar ventas (RF-13).");
            }
            return;
        }

        // Sin turno o sin usuario la venta no se puede imputar: no se inventa un valor por defecto.
        if (TurnoActivo is not { } turno || _session.IdUsuario is not int idUsuario)
        {
            _dialogService.MostrarAlerta(
                "Sesión incompleta",
                "No se pudo identificar el turno de caja o el usuario de la sesión. Vuelva a cargar el estado de la caja o a iniciar sesión.");
            return;
        }

        if (!ConfirmarCobroAOtroCliente())
        {
            return;
        }

        try
        {
            IsBusy = true;

            if (!await PrepararTicketParaCobroAsync())
            {
                return;
            }

            IsBusy = false;
            var (opcionesFacturacion, configuracionLeida) = await ObtenerOpcionesFacturacionAsync();
            var resultadoCobro = await _dialogService.MostrarCobroModalAsync(Total, Cliente, opcionesFacturacion);
            // DC-15: con total $ 0 el cobro se confirma sin pagos.
            if (resultadoCobro is null || (resultadoCobro.Pagos.Count == 0 && Total > 0m))
            {
                // Operación cancelada por el cajero
                return;
            }

            IsBusy = true;
            var crearVentaDto = new CrearVentaDto
            {
                IdTurno = turno.IdTurno,
                IdUsuario = idUsuario,
                IdCliente = Cliente?.IdCliente,
                IdPresupuestoOrigen = PresupuestoCargado?.Id,
                IdListaOrigen = ListaCargada?.Id,
                Descuento = DescuentoGeneral,
                Items = CrearDetallesDelTicket(),
                Pagos = resultadoCobro.Pagos,
                ImprimirTicket = resultadoCobro.ImprimirTicket,
                // Sin configuración legible el modal no mostró el check: se factura como antes y el servicio decide.
                Facturar = !configuracionLeida || resultadoCobro.Facturar
            };

            var (completado, venta) = await RegistrarConLeyendaAsync(crearVentaDto);
            if (completado)
            {
                VaciarTicket();
                AvisarResultadoFiscal(venta?.DatosFiscales);
            }
        }
        catch (ValidationException ex)
        {
            _dialogService.MostrarAlerta("Venta no registrada", string.Join("\n", ex.Errors.Select(e => e.ErrorMessage)));
        }
        catch (ConflictoDeConcurrenciaException ex)
        {
            // Otra terminal vendió o modificó los mismos artículos: el ticket se conserva para reintentar.
            _dialogService.MostrarAlerta("Datos actualizados por otra terminal", ex.Message);
        }
        catch (TerminalSinPuntoVentaException ex)
        {
            // FE-10: error de configuración, no de red. Se rechaza antes de confirmar y el ticket se conserva.
            _dialogService.MostrarAlerta(
                "Terminal sin punto de venta",
                $"La terminal {ex.NombreTerminal} no tiene punto de venta fiscal asignado. " +
                "Un Gerente debe asignarlo en Ajustes > Facturación electrónica.");
        }
        catch (ReceptorNoIdentificadoException ex)
        {
            // FE-20: el total alcanza el tope de Consumidor Final anónimo. El ticket se conserva para elegir el cliente.
            _dialogService.MostrarAlerta(
                "Identifique al cliente",
                string.Create(
                    CulturaArgentina,
                    $"El total ({ex.Total:C2}) alcanza el tope de {ex.Tope:C2} para vender a un Consumidor Final sin identificar. ") +
                "Seleccione un cliente con DNI, CUIL o CUIT (F4 o el botón Cambiar) y vuelva a cobrar.");
        }
        catch (DomainException ex)
        {
            // Regla de negocio (stock, límite de crédito, precio cambiado): es información para el cajero, no una
            // falla del sistema. El ticket se conserva.
            _dialogService.MostrarAlerta("Venta no registrada", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al registrar la venta en mostrador: {Mensaje}", ex.Message);
            _dialogService.MostrarError("Error de Cobro", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Lee de la configuración comercial si la facturación está activa y la política (VF-03, VF-04), en la fila de acceso
    /// a datos y fuera del hilo de la UI (Ley 4). Si la lectura falla no se bloquea el cobro: se registra el error y se
    /// devuelve <c>Leida = false</c>, con lo que la venta se factura como antes de este módulo.
    /// </summary>
    private async Task<(OpcionesFacturacionCobro Opciones, bool Leida)> ObtenerOpcionesFacturacionAsync()
    {
        if (_configuracionComercial is null)
        {
            return (OpcionesFacturacionCobro.Inactiva, false);
        }

        try
        {
            var (completado, datos) = await _accesoDatos.EjecutarEnFilaAsync(
                token => _configuracionComercial.ObtenerDatosFiscalesAsync(token));
            if (completado)
            {
                return (new OpcionesFacturacionCobro(datos.FacturacionActiva, datos.PoliticaFacturacion), true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer la configuración fiscal para el cobro: {Mensaje}", ex.Message);
        }

        return (OpcionesFacturacionCobro.Inactiva, false);
    }

    /// <summary>
    /// Registra la venta mostrando la leyenda del cobro: "Registrando venta…" y, pasada
    /// <see cref="EsperaTextoAutorizacion"/>, "Autorizando con ARCA…". La espera de hasta 12 s (FE-11) corre en la fila de
    /// acceso a datos, fuera del hilo de la UI (Ley 4).
    /// </summary>
    private async Task<(bool Completado, VentaResponseDto? Venta)> RegistrarConLeyendaAsync(CrearVentaDto crearVentaDto)
    {
        using var cancelarLeyenda = new CancellationTokenSource();
        TextoCobroEnCurso = "Registrando venta…";
        var cambioDeLeyenda = CambiarLeyendaAAutorizandoAsync(cancelarLeyenda.Token);
        try
        {
            var (completado, venta) = await _accesoDatos.EjecutarEnFilaAsync(
                token => _ventaService.RegistrarVentaAsync(crearVentaDto, token));
            return (completado, venta);
        }
        finally
        {
            await cancelarLeyenda.CancelAsync();
            await cambioDeLeyenda;
            TextoCobroEnCurso = string.Empty;
        }
    }

    private async Task CambiarLeyendaAAutorizandoAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(EsperaTextoAutorizacion, token);
            TextoCobroEnCurso = "Autorizando con ARCA…";
        }
        catch (OperationCanceledException)
        {
            // El cobro terminó antes de la espera: no hubo espera a ARCA que mostrar.
        }
    }

    /// <summary>
    /// FE-22: informa el resultado fiscal sin bloquear. Sin datos fiscales (facturación inactiva) no hay nada que avisar.
    /// Cualquier estado distinto de autorizado es una contingencia: la venta ya está registrada (RF-17) y se imprimió el
    /// comprobante "No válido como factura"; la factura se emite o concilia desde la Consola Fiscal.
    /// </summary>
    private void AvisarResultadoFiscal(DatosFiscalesTicketDto? datosFiscales)
    {
        if (datosFiscales is null)
        {
            return;
        }

        var comprobante = datosFiscales.Comprobante;
        switch (comprobante.Estado)
        {
            case EstadoComprobanteFiscalEnum.Autorizado:
                _avisos.Mostrar(
                    $"{NombreDelTipo(comprobante.TipoComprobante)} N.º {comprobante.NumeroFormateado} · CAE {comprobante.Cae}",
                    TipoAvisoFlotanteEnum.Exito);
                break;

            case EstadoComprobanteFiscalEnum.Rechazado:
                var motivo = string.IsNullOrWhiteSpace(comprobante.MotivoUltimoError)
                    ? "sin motivo informado"
                    : comprobante.MotivoUltimoError.Trim().TrimEnd('.');
                _avisos.Mostrar(
                    $"ARCA rechazó el comprobante: {motivo}. Corrija los datos del cliente y reintente desde la Consola Fiscal.",
                    TipoAvisoFlotanteEnum.Advertencia);
                break;

            default:
                _avisos.Mostrar(
                    "La venta se registró. ARCA no respondió: se imprimió un comprobante no válido como factura " +
                    "y la factura se emitirá desde la Consola Fiscal.",
                    TipoAvisoFlotanteEnum.Advertencia);
                break;
        }
    }

    private static string NombreDelTipo(TipoComprobanteFiscalEnum tipo) => tipo switch
    {
        TipoComprobanteFiscalEnum.FacturaA => "Factura A",
        TipoComprobanteFiscalEnum.FacturaB => "Factura B",
        TipoComprobanteFiscalEnum.FacturaC => "Factura C",
        _ => "Comprobante"
    };

    /// <summary>
    /// PE-18: cobrar un presupuesto <b>vigente</b> a un cliente distinto de aquel para el que se emitió pide confirmación,
    /// porque le da al otro cliente los precios pactados y consume el presupuesto del primero. Es una decisión del
    /// cajero (paga otra persona, o el cliente se identifica al pagar), no una regla de negocio: el servidor la sigue
    /// permitiendo, como el descuento (PS-15). No pregunta si el presupuesto fue a Consumidor Final (nadie tenía el
    /// compromiso de precio) ni si venció (el ticket ya está a precios de catálogo, PS-03).
    /// </summary>
    /// <returns><c>false</c> si el cajero no confirma.</returns>
    private bool ConfirmarCobroAOtroCliente()
    {
        if (PresupuestoCargado is not { Vigente: true, IdCliente: int idClientePresupuesto } presupuesto
            || idClientePresupuesto == Cliente?.IdCliente)
        {
            return true;
        }

        var paraQuien = string.IsNullOrWhiteSpace(presupuesto.ClienteNombre) ? "otro cliente" : presupuesto.ClienteNombre;

        return _dialogService.Confirmar(
            "Presupuesto de otro cliente",
            $"El presupuesto N.º {presupuesto.Numero} fue emitido para {paraQuien}.\n\n" +
            $"¿Cobrarlo a {ClienteNombre} con los precios pactados? El presupuesto quedará convertido y {paraQuien} ya no podrá usarlo.\n\n" +
            "Para darle el mismo presupuesto a otro cliente sin consumirlo, use Guardar como → Presupuesto (F3).");
    }

    /// <summary>
    /// Verifica el ticket contra el catálogo antes de abrir el cobro: actualiza los precios que cambiaron (D-14),
    /// frena si hay artículos dados de baja o sin stock, y ofrece fraccionar las presentaciones (RF-10, D-13).
    /// Es una ayuda para el cajero; RegistrarVentaAsync vuelve a validar todo al confirmar.
    /// </summary>
    /// <returns><c>false</c> si el cobro no puede continuar.</returns>
    private async Task<bool> PrepararTicketParaCobroAsync()
    {
        var detalles = CrearDetallesDelTicket();
        int? idPresupuestoOrigen = PresupuestoCargado?.Id;
        var (completado, verificacion) = await _accesoDatos.EjecutarEnFilaAsync(
            token => _ventaService.VerificarTicketAsync(detalles, idPresupuestoOrigen, token));
        if (!completado)
        {
            return false;
        }

        if (verificacion.ArticulosNoDisponibles.Count > 0)
        {
            _dialogService.MostrarAlerta(
                "Artículos dados de baja",
                "Quite del ticket los siguientes artículos, que ya no están disponibles:\n" +
                string.Join("\n", verificacion.ArticulosNoDisponibles.Select(d => $"• {d}")));
            return false;
        }

        if (verificacion.PreciosActualizados.Count > 0)
        {
            AplicarPreciosActualizados(verificacion.PreciosActualizados);
        }

        // Si algún faltante no se puede cubrir, se informan todos y no se fracciona nada: abrir un pack para una venta
        // que igual no se va a poder cobrar dejaría stock movido sin motivo.
        var sinSolucion = verificacion.Faltantes.Where(f => !f.PuedeFraccionar).ToList();
        if (sinSolucion.Count > 0)
        {
            _dialogService.MostrarAlerta(
                "Stock insuficiente",
                string.Join("\n", sinSolucion.Select(DescribirFaltante)));
            return false;
        }

        foreach (var faltante in verificacion.Faltantes)
        {
            if (!await OfrecerFraccionarAsync(faltante))
            {
                return false;
            }
        }

        return true;
    }

    private void AplicarPreciosActualizados(IReadOnlyList<PrecioActualizadoDto> preciosActualizados)
    {
        foreach (var cambio in preciosActualizados)
        {
            var item = Items.FirstOrDefault(i => i.IdArticulo == cambio.IdArticulo);
            if (item != null)
            {
                item.PrecioUnitario = cambio.PrecioActual;
            }
        }

        RecalcularTotales();

        _dialogService.MostrarAlerta(
            "Precios actualizados",
            "Los siguientes precios cambiaron en el catálogo y se actualizaron en el ticket:\n" +
            string.Join("\n", preciosActualizados.Select(c =>
                $"• {c.Descripcion}: {c.PrecioAnterior.ToString("C2", CulturaArgentina)} → {c.PrecioActual.ToString("C2", CulturaArgentina)}")) +
            $"\n\nNuevo total: {TotalFormateado}");
    }

    /// <summary>
    /// RF-10: el POS ofrece fraccionar el origen, pero no lo hace sin la confirmación del cajero.
    /// </summary>
    private async Task<bool> OfrecerFraccionarAsync(FaltanteStockDto faltante)
    {
        int unidadesQueSeSuman = faltante.OrigenesAFraccionar * (faltante.UnidadesPorOrigen ?? 0);
        bool confirma = _dialogService.Confirmar(
            "Fraccionar presentación",
            $"Faltan {faltante.Faltante} de '{faltante.Descripcion}' (hay {faltante.StockActual}).\n\n" +
            $"¿Abrir {faltante.OrigenesAFraccionar} de '{faltante.DescripcionOrigen}' (quedan {faltante.StockOrigen})? " +
            $"Se sumarán {unidadesQueSeSuman} unidades.");

        if (!confirma)
        {
            return false;
        }

        var fraccionar = new FraccionarDto
        {
            IdArticuloDerivado = faltante.IdArticulo,
            CantidadOrigen = faltante.OrigenesAFraccionar
        };
        var (completado, unidadesObtenidas) = await _accesoDatos.EjecutarEnFilaAsync(token => _inventarioService.FraccionarAsync(fraccionar, token));
        if (!completado)
        {
            return false;
        }

        var item = Items.FirstOrDefault(i => i.IdArticulo == faltante.IdArticulo);
        if (item != null)
        {
            item.StockActual = faltante.StockActual + unidadesObtenidas;
        }

        return true;
    }

    private static string DescribirFaltante(FaltanteStockDto faltante)
    {
        string detalle = $"• {faltante.Descripcion}: se piden {faltante.CantidadSolicitada} y hay {faltante.StockActual}.";

        if (faltante.OrigenesAFraccionar > 0 && faltante.DescripcionOrigen != null)
        {
            detalle += $" Tampoco alcanza fraccionando: harían falta {faltante.OrigenesAFraccionar} de '{faltante.DescripcionOrigen}' y quedan {faltante.StockOrigen}.";
        }

        return detalle;
    }

    private List<DetalleVentaDto> CrearDetallesDelTicket()
    {
        return Items.Select(i => new DetalleVentaDto
        {
            IdArticulo = i.IdArticulo,
            CodigoBarras = i.CodigoBarras,
            Descripcion = i.Descripcion,
            Cantidad = i.Cantidad,
            PrecioUnitario = i.PrecioUnitario,
            Descuento = i.Descuento
        }).ToList();
    }

    /// <summary>
    /// Vacía el ticket y lo desvincula del presupuesto o de la lista de los que venía, si los había (F8 y fin de la venta).
    /// También lo usa cargar un presupuesto, que reemplaza el ticket entero y por eso desvincula la lista (L-21).
    /// </summary>
    private void VaciarTicket()
    {
        Items.Clear();
        DescuentoGeneral = null;
        Cliente = null;
        PresupuestoCargado = null;
        ListaCargada = null;
        RecalcularTotales();
    }

    /// <summary>
    /// ✕ de la etiqueta del presupuesto: quita el presupuesto y los renglones que trajo, junto con su descuento, que
    /// era parte de lo pactado (PS-15). Los artículos que el cajero agregó aparte quedan en el ticket a precio de
    /// catálogo, y el cliente se conserva. Un artículo del presupuesto al que se le sumaron unidades sale entero, porque
    /// es una sola línea. No pide confirmación, igual que la ✕ del pedido en Compras.
    /// </summary>
    [RelayCommand]
    public void QuitarPresupuesto()
    {
        if (PresupuestoCargado is null)
        {
            return;
        }

        DescuentoGeneral = null;
        foreach (var item in Items.Where(i => i.EsDePresupuesto).ToList())
        {
            Items.Remove(item);
        }

        PresupuestoCargado = null;
        ReenumerarItems();
        RecalcularTotales();
    }

    // ------------------------------------------------------------------ //
    // Listas de artículos (RF-30)                                         //
    // ------------------------------------------------------------------ //

    /// <summary>
    /// F7 → Lista: elige una lista y la carga en el ticket a precio de catálogo (L-08). Avisa antes de omitir artículos
    /// dados de baja o de cargar renglones sin stock suficiente (L-13). Con el ticket vacío carga directo; con artículos
    /// pregunta Reemplazar o Agregar (L-14); con un presupuesto cargado solo ofrece Reemplazar, que además lo desvincula
    /// (L-15). Cancelar en cualquier paso deja el ticket como estaba.
    /// </summary>
    [RelayCommand]
    public async Task CargarListaAsync()
    {
        var selector = new SeleccionarListaViewModel(_listaService, _accesoDatos, _logger, nube: _nube);

        if (_listaDialogService.MostrarSeleccionarLista(selector) is not int idLista)
        {
            return;
        }

        var lista = await ObtenerListaParaVentaAsync(idLista);
        if (lista is null)
        {
            return;
        }

        if (lista.Renglones.Count == 0)
        {
            _listaDialogService.MostrarInformacion(
                "Lista sin artículos disponibles",
                $"Todos los artículos de la lista «{lista.Nombre}» están dados de baja: no hay nada para cargar en el ticket.\n" +
                string.Join("\n", lista.ArticulosNoDisponibles.Select(d => $"• {d}")));
            return;
        }

        if (lista.RequiereConfirmacion && !_listaDialogService.Confirmar("Cargar lista", ArmarAvisoDeLista(lista)))
        {
            return;
        }

        var respuesta = RespuestaCargaLista.Reemplazar;
        if (Items.Count > 0)
        {
            respuesta = _listaDialogService.PreguntarReemplazarOAgregar(lista.Nombre, permitirAgregar: !TienePresupuestoCargado);
            if (respuesta == RespuestaCargaLista.Cancelar)
            {
                return;
            }
        }

        LimpiarBuscador();

        if (respuesta == RespuestaCargaLista.Agregar && !TienePresupuestoCargado)
        {
            AgregarRenglonesDeLista(lista);
        }
        else
        {
            ReemplazarTicketPorLista(lista);
        }

        RecalcularTotales();
    }

    private async Task<ListaParaVentaDto?> ObtenerListaParaVentaAsync(int idLista)
    {
        try
        {
            var (completado, lista) = await _accesoDatos.EjecutarEnFilaAsync(token => _listaService.ObtenerParaVentaAsync(idLista, token));
            return completado ? lista : null;
        }
        catch (DomainException ex)
        {
            // Entre otros, "No se encontró la lista N" (dada de baja desde otra terminal con el selector abierto).
            _listaDialogService.MostrarAlerta("Lista no disponible", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al recuperar la lista {IdLista} para venderla en el Punto de venta", idLista);
            _listaDialogService.MostrarError("Error al cargar la lista", ex.Message);
        }

        return null;
    }

    private static string ArmarAvisoDeLista(ListaParaVentaDto lista)
    {
        var partes = new List<string>();

        if (lista.ArticulosNoDisponibles.Count > 0)
        {
            partes.Add("Se omitirán (dados de baja):\n" + string.Join("\n", lista.ArticulosNoDisponibles.Select(d => $"• {d}")));
        }

        if (lista.Faltantes.Count > 0)
        {
            partes.Add("Stock insuficiente:\n" + string.Join("\n", lista.Faltantes.Select(DescribirFaltante)));
        }

        return string.Join("\n\n", partes) + "\n\n¿Desea continuar?";
    }

    /// <summary>
    /// Reemplazar: el ticket queda con los renglones de la lista y vinculado a ella. Se conserva el cliente (la lista no
    /// trae uno); el descuento y el presupuesto, si lo había, se sueltan porque eran parte del ticket que se reemplaza.
    /// </summary>
    private void ReemplazarTicketPorLista(ListaParaVentaDto lista)
    {
        Items.Clear();
        PresupuestoCargado = null;

        foreach (var renglon in lista.Renglones)
        {
            Items.Add(CrearItemDeLista(renglon));
        }

        DescuentoGeneral = lista.Descuento;

        ListaCargada = new ListaCargada(lista.IdLista, lista.Nombre, lista.FechaModificacion);
        ItemSeleccionado = Items.FirstOrDefault();
    }

    /// <summary>
    /// Agregar: suma la cantidad de la lista a la línea del artículo si ya estaba en el ticket, o agrega una línea nueva.
    /// La venta conserva la primera lista cargada (L-20): si el ticket ya tenía una, no cambia; si era un ticket armado a
    /// mano, la establece.
    /// </summary>
    private void AgregarRenglonesDeLista(ListaParaVentaDto lista)
    {
        foreach (var renglon in lista.Renglones)
        {
            var existente = Items.FirstOrDefault(i => i.IdArticulo == renglon.IdArticulo);
            if (existente is not null)
            {
                existente.Cantidad += renglon.Cantidad;
            }
            else
            {
                Items.Add(CrearItemDeLista(renglon));
            }
        }

        ListaCargada ??= new ListaCargada(lista.IdLista, lista.Nombre, lista.FechaModificacion);
        ItemSeleccionado ??= Items.FirstOrDefault();

        // DC-13: el descuento general de la lista afectaría a artículos ajenos a ella, así que no se trae.
        if (lista.Descuento is not null)
        {
            _avisos.Mostrar(
                $"El descuento general de «{lista.Nombre}» ({lista.Descuento.Etiqueta}) no se aplicó al agregarla.",
                TipoAvisoFlotanteEnum.Informacion);
        }
    }

    /// <summary>
    /// Una línea de lista es una línea común del POS (igual que <see cref="AgregarArticuloAlTicket"/>): precio de catálogo,
    /// sin tope de cantidad y sin marca de presupuesto.
    /// </summary>
    private ItemVentaPosViewModel CrearItemDeLista(RenglonListaParaVentaDto renglon)
    {
        return new ItemVentaPosViewModel
        {
            NumeroItem = Items.Count + 1,
            IdArticulo = renglon.IdArticulo,
            CodigoBarras = renglon.CodigoBarras,
            Descripcion = renglon.Descripcion,
            PrecioUnitario = renglon.PrecioActual,
            Cantidad = renglon.Cantidad,
            StockActual = renglon.StockActual,
            EsServicio = renglon.EsServicio,
            Descuento = renglon.Descuento
        };
    }

    /// <summary>
    /// F3 → Lista: guarda los artículos y cantidades del ticket como lista (la lista no guarda precios). Si el ticket
    /// vino de una lista, el diálogo ofrece actualizarla (L-16). El ticket no se limpia: queda vinculado a la lista
    /// guardada, así un segundo "Guardar como → Lista" ofrece Actualizar. Con un presupuesto cargado la lista se guarda
    /// pero el ticket no se vincula a ella: un ticket nunca queda vinculado a las dos cosas (L-15, L-21).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeGuardarComoLista))]
    public void GuardarComoLista()
    {
        if (_session.IdUsuario is not int idUsuario)
        {
            _listaDialogService.MostrarAlerta(
                "Sesión incompleta",
                "No se pudo identificar el usuario de la sesión. Vuelva a iniciar sesión para guardar la lista.");
            return;
        }

        var renglones = Items
            .Select(i => new RenglonListaEntradaDto { IdArticulo = i.IdArticulo, Cantidad = i.Cantidad, Descuento = i.Descuento })
            .ToList();

        var viewModel = new GuardarListaViewModel(idUsuario, renglones, ListaCargada, _listaService, _accesoDatos, _logger, DescuentoGeneral);

        if (!_listaDialogService.MostrarGuardarLista(viewModel) || viewModel.ListaGuardada is not { } guardada)
        {
            return;
        }

        if (!TienePresupuestoCargado)
        {
            ListaCargada = new ListaCargada(guardada.IdLista, guardada.Nombre, guardada.FechaModificacion);
        }

        _avisos.Mostrar(
            $"La lista «{guardada.Nombre}» quedó guardada con {renglones.Count} " +
            (renglones.Count == 1 ? "artículo." : "artículos."),
            TipoAvisoFlotanteEnum.Exito);
    }

    /// <summary>
    /// ✕ de la ficha de la lista: solo desvincula el ticket de la lista (la venta deja de llevar <c>IdListaOrigen</c>). No
    /// quita artículos: con "Agregar" la cantidad de una línea puede mezclar unidades de la lista y manuales, así que no
    /// hay un "los artículos de la lista" que quitar sin ambigüedad. Para vaciar el ticket está F8.
    /// </summary>
    [RelayCommand]
    public void QuitarLista()
    {
        ListaCargada = null;
    }

    // ------------------------------------------------------------------ //
    // Presupuestos (RF-11, RF-12)                                         //
    // ------------------------------------------------------------------ //

    /// <summary>
    /// F3: guarda el ticket como presupuesto. No exige turno de caja abierto (PS-17): solo hace falta el usuario de la
    /// sesión, que figura como quien lo emite. Si el presupuesto queda guardado, el ticket se limpia sin pedir confirmación
    /// (su contenido ya está a salvo); si se cancela, el ticket queda como estaba.
    /// Con un presupuesto cargado emite uno NUEVO e independiente (PE-15): el cargado no se toca y sigue pendiente (no es
    /// "Corregir"). Los precios salen del catálogo de hoy (PE-16, RF-11, D-11) y el título se precarga con el del cargado (PE-17).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PuedeGuardarComoPresupuesto))]
    public async Task GuardarComoPresupuestoAsync()
    {
        if (_session.IdUsuario is not int idUsuario)
        {
            _dialogService.MostrarAlerta(
                "Sesión incompleta",
                "No se pudo identificar el usuario de la sesión. Vuelva a iniciar sesión para guardar el presupuesto.");
            return;
        }

        // Sin presupuesto cargado el precio pactado es el que muestra el ticket (que ya es el de catálogo); con uno cargado
        // el ticket puede traer el precio pactado, así que se pasa a los precios de hoy. El servidor igual los compara con
        // el catálogo y nunca usa el que le llega (D-11).
        var precios = new Dictionary<int, decimal>();
        PresupuestoCargado? baseCargado = PresupuestoCargado;

        if (baseCargado is not null)
        {
            VerificacionTicketDto? verificacion;
            try
            {
                var detalles = CrearDetallesDelTicket();
                var (completado, resultado) = await _accesoDatos.EjecutarEnFilaAsync(
                    token => _ventaService.VerificarTicketAsync(detalles, null, token));
                verificacion = completado ? resultado : null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo verificar los precios del ticket contra el catálogo para el presupuesto nuevo");
                _dialogService.MostrarError(
                    "Error inesperado",
                    "No se pudieron verificar los precios del catálogo. El detalle quedó registrado en el log.");
                return;
            }

            if (verificacion is null)
            {
                return;
            }

            if (verificacion.ArticulosNoDisponibles.Count > 0)
            {
                _dialogService.MostrarAlerta(
                    "Artículos dados de baja",
                    "Quite del ticket los siguientes artículos, que ya no están disponibles, para guardar el presupuesto:\n" +
                    string.Join("\n", verificacion.ArticulosNoDisponibles.Select(d => $"• {d}")));
                return;
            }

            precios = verificacion.PreciosActualizados.ToDictionary(p => p.IdArticulo, p => p.PrecioActual);
        }

        var renglones = Items.Select(i => new DetallePresupuestoDto
        {
            IdArticulo = i.IdArticulo,
            CodigoBarras = i.CodigoBarras,
            Descripcion = i.Descripcion,
            Cantidad = i.Cantidad,
            PrecioUnitarioPactado = precios.TryGetValue(i.IdArticulo, out var precioActual) ? precioActual : i.PrecioUnitario,
            Descuento = i.Descuento
        }).ToList();

        // Mismo cálculo que el ticket, a los precios de hoy.
        decimal subtotalAPreciosDeHoy = renglones.Sum(r => r.SubtotalItem);
        decimal total = subtotalAPreciosDeHoy - (DescuentoGeneral?.CalcularSobre(subtotalAPreciosDeHoy) ?? 0m);

        var viewModel = new GuardarPresupuestoViewModel(
            idUsuario,
            Cliente?.IdCliente,
            Cliente?.RazonSocialONombre,
            DescuentoGeneral,
            total,
            renglones,
            _presupuestoService,
            _presupuestoDialogService,
            _accesoDatos,
            _logger,
            baseCargado?.Id,
            baseCargado?.Titulo,
            precios.Count);

        if (_presupuestoDialogService.MostrarGuardarPresupuesto(viewModel))
        {
            VaciarTicket();
        }
    }

    /// <summary>
    /// F7: recupera un presupuesto elegido de una lista (con el cliente del ticket como prefiltro) y lo carga en el ticket. Si el ticket actual tiene artículos pide
    /// confirmación antes de reemplazarlo, y si el presupuesto cambió desde que se emitió (venció, faltan unidades o hay
    /// artículos dados de baja) muestra primero la alerta; cancelarla deja el ticket como estaba.
    /// </summary>
    [RelayCommand]
    public async Task RecuperarPresupuestoAsync()
    {
        var viewModel = new RecuperarPresupuestoViewModel(
            _presupuestoService,
            _accesoDatos,
            _logger,
            Cliente?.IdCliente,
            Cliente?.RazonSocialONombre,
            nube: _nube);

        var presupuesto = _presupuestoDialogService.MostrarRecuperarPresupuesto(viewModel);
        if (presupuesto is null)
        {
            return;
        }

        if (Items.Count > 0 && !_dialogService.Confirmar(
                "Recuperar presupuesto",
                "El ticket actual se reemplazará por el presupuesto. ¿Desea continuar?"))
        {
            return;
        }

        if (presupuesto.RequiereConfirmacion
            && !_presupuestoDialogService.MostrarAlertaPreciosPresupuesto(new AlertaPreciosPresupuestoViewModel(presupuesto)))
        {
            return;
        }

        if (presupuesto.Renglones.Count == 0)
        {
            _dialogService.MostrarAlerta(
                "Presupuesto sin artículos disponibles",
                "Todos los artículos del presupuesto fueron dados de baja: no hay nada para cargar en el ticket.");
            return;
        }

        await CargarPresupuestoAsync(presupuesto);
    }

    /// <summary>
    /// Arma el ticket con los renglones del presupuesto: precio a cobrar (el pactado si está vigente, el de catálogo si venció,
    /// PS-02 y PS-03) y, solo si está vigente, la cantidad presupuestada como tope (PS-04). El descuento se precarga (PS-15).
    /// </summary>
    private async Task CargarPresupuestoAsync(PresupuestoParaVentaDto presupuesto)
    {
        // El cliente se busca antes de tocar el ticket: si la búsqueda falla, el ticket queda como estaba.
        ClienteDto? cliente = null;
        bool clienteNoEncontrado = false;

        if (presupuesto.IdCliente is int idCliente)
        {
            try
            {
                var (_, encontrado) = await _accesoDatos.EjecutarEnFilaAsync(token => _clienteService.ObtenerClientePorIdAsync(idCliente, token));
                cliente = encontrado;
                clienteNoEncontrado = encontrado is null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo buscar el cliente {IdCliente} del presupuesto {IdPresupuesto}", idCliente, presupuesto.IdPresupuesto);
                clienteNoEncontrado = true;
            }
        }

        VaciarTicket();
        LimpiarBuscador();

        foreach (var renglon in presupuesto.Renglones)
        {
            Items.Add(new ItemVentaPosViewModel
            {
                NumeroItem = Items.Count + 1,
                IdArticulo = renglon.IdArticulo,
                CodigoBarras = renglon.CodigoBarras,
                Descripcion = renglon.Descripcion,
                PrecioUnitario = renglon.PrecioACobrar,
                Cantidad = renglon.Cantidad,
                StockActual = renglon.StockActual,
                EsServicio = renglon.EsServicio,
                EsDePresupuesto = true,
                Descuento = renglon.Descuento,
                CantidadMaxima = presupuesto.EstaVigente ? renglon.Cantidad : null
            });
        }

        Cliente = cliente;

        // DC-14: se conserva aunque haya vencido; un monto mayor que el subtotal se topa al calcular (DC-05).
        DescuentoGeneral = presupuesto.Descuento;
        PresupuestoCargado = new PresupuestoCargado(
            presupuesto.IdPresupuesto,
            presupuesto.Titulo,
            presupuesto.EstaVigente,
            presupuesto.FechaVencimiento,
            presupuesto.IdCliente,
            presupuesto.ClienteNombre);
        ItemSeleccionado = Items.FirstOrDefault();
        RecalcularTotales();

        if (clienteNoEncontrado)
        {
            _dialogService.MostrarAlerta(
                "Cliente no disponible",
                "No se pudo cargar el cliente del presupuesto: el ticket quedó como Consumidor Final. Puede elegirlo con F4.");
        }
    }

    /// <summary>
    /// Fija el turno de la terminal y deriva de él quién puede vender: la caja está "abierta" para este mostrador solo si
    /// el turno abierto es del usuario de la sesión. Si es de otro cajero queda <see cref="TurnoAjeno"/>: el servicio
    /// rechazaría la venta (MT-14), y es mejor decirlo antes de armar un ticket que no se podrá cobrar.
    /// </summary>
    private void AplicarTurno(TurnoCajaDto? turno)
    {
        var abierto = turno?.Estado == EstadoTurnoEnum.Abierto;

        TurnoActivo = turno;
        TurnoAjeno = abierto && _session.IdUsuario is int idSesion && turno!.IdUsuario != idSesion;
        CajaAbierta = abierto && !TurnoAjeno;
    }

    [RelayCommand]
    public Task CargarEstadoCajaAsync()
    {
        return _accesoDatos.EjecutarOperacionAsync(
            token => Task.Run(() => _cajaService.ObtenerTurnoActivoAsync(token), token),
            turno =>
            {
                AplicarTurno(turno);
                EstadoCajaVerificado = true;
            },
            ex =>
            {
                _logger.LogWarning(ex, "No se pudo recuperar el turno de caja activo: {Mensaje}", ex.Message);
                CajaAbierta = false;
                EstadoCajaVerificado = true;
            });
    }

    /// <summary>
    /// Abre el turno desde el mostrador con el diálogo de apertura de la pantalla de Caja (RF-13). El turno queda a nombre
    /// del usuario de la sesión, y la apertura espera su turno sobre el DbContext de la pantalla como cualquier acceso (H-19).
    /// </summary>
    [RelayCommand]
    public async Task AbrirCajaAsync()
    {
        if (CajaAbierta || TurnoAjeno)
        {
            return;
        }

        if (_session.IdUsuario is not int idUsuario)
        {
            _dialogService.MostrarAlerta(
                "Sesión incompleta",
                "No se pudo identificar el usuario de la sesión. Vuelva a iniciar sesión para abrir la caja.");
            return;
        }

        if (_cajaDialogService.MostrarDialogoApertura(out decimal saldoInicial) != true)
        {
            return;
        }

        var dto = new AperturaTurnoDto
        {
            IdUsuario = idUsuario,
            SaldoInicial = saldoInicial
        };

        await _accesoDatos.EjecutarOperacionAsync(
            token => Task.Run(() => _cajaService.AbrirTurnoAsync(dto, token), token),
            AplicarTurno,
            ex =>
            {
                if (ex is ValidationException validacion)
                {
                    _dialogService.MostrarAlerta("Caja no abierta", string.Join("\n", validacion.Errors.Select(e => e.ErrorMessage)));
                }
                else if (ex is DomainException)
                {
                    // Regla de negocio (por ejemplo, ya hay un turno abierto en otra terminal): información, no falla.
                    _dialogService.MostrarAlerta("Caja no abierta", ex.Message);
                }
                else
                {
                    _logger.LogError(ex, "Error al abrir la caja desde el mostrador: {Mensaje}", ex.Message);
                    _dialogService.MostrarError("Error de apertura", ex.Message);
                }
            });
    }

    public void AgregarArticuloAlTicket(ArticuloVentaDto articulo)
    {
        // Si el artículo ya está en el ticket, incrementamos la cantidad
        var existente = Items.FirstOrDefault(i => i.IdArticulo == articulo.IdArticulo);
        if (existente != null)
        {
            // PS-04: una línea de un presupuesto vigente no pasa de lo presupuestado; sumar un artículo más sería cobrarlo al
            // precio pactado sin que figure en el presupuesto.
            if (existente.CantidadMaxima is { } maxima && existente.Cantidad + 1 > maxima)
            {
                ItemSeleccionado = existente;
                _dialogService.MostrarAlerta(
                    "Cantidad presupuestada",
                    $"'{existente.Descripcion}' ya está en la cantidad presupuestada ({maxima}) y no se puede superar. " +
                    "Para vender más unidades, cobre este presupuesto y haga otra venta.");
                return;
            }

            existente.Cantidad++;
            RecalcularTotales();
            ItemSeleccionado = existente;
            return;
        }

        var nuevoItem = new ItemVentaPosViewModel
        {
            NumeroItem = Items.Count + 1,
            IdArticulo = articulo.IdArticulo,
            CodigoBarras = articulo.CodigoBarras,
            Descripcion = articulo.Descripcion,
            PrecioUnitario = articulo.PrecioVenta,
            Cantidad = 1,
            StockActual = articulo.StockActual,
            EsServicio = articulo.EsServicio
        };

        Items.Add(nuevoItem);
        ItemSeleccionado = nuevoItem;
        RecalcularTotales();
    }

    public void LimpiarBuscador()
    {
        TextoBusqueda = string.Empty;
        ResultadosBusqueda.Clear();
        MostrarPopupBusqueda = false;
        IndiceResultadoSeleccionado = -1;
    }

    private void ReenumerarItems()
    {
        for (int i = 0; i < Items.Count; i++)
        {
            Items[i].NumeroItem = i + 1;
        }
    }

    /// <summary>Botón de descuento de una línea (RF-38). Cualquier operador puede (DC-07), incluso con un presupuesto vigente (PS-15).</summary>
    [RelayCommand]
    public void AplicarDescuentoItem(ItemVentaPosViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        var resultado = _dialogService.MostrarDescuento($"Descuento de {item.Descripcion}", item.ImporteBruto, item.Descuento);
        if (resultado is not null)
        {
            item.Descuento = resultado.Descuento;
        }
    }

    [RelayCommand(CanExecute = nameof(TieneItems))]
    public void AplicarDescuentoGeneral()
    {
        var resultado = _dialogService.MostrarDescuento("Descuento de la compra", Subtotal, DescuentoGeneral);
        if (resultado is not null)
        {
            DescuentoGeneral = resultado.Descuento;
        }
    }

    private void RecalcularTotales()
    {
        OnPropertyChanged(nameof(SubtotalBruto));
        OnPropertyChanged(nameof(SubtotalBrutoFormateado));
        OnPropertyChanged(nameof(DescuentoItems));
        OnPropertyChanged(nameof(TieneDescuentoItems));
        OnPropertyChanged(nameof(DescuentoItemsFormateado));
        OnPropertyChanged(nameof(Descuento));
        OnPropertyChanged(nameof(DescuentoFormateado));
        AplicarDescuentoGeneralCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CantidadTotalArticulos));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(SubtotalFormateado));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(TotalFormateado));
        OnPropertyChanged(nameof(PuedeCobrar));
        OnPropertyChanged(nameof(TieneItems));
        OnPropertyChanged(nameof(PuedeLimpiar));
        OnPropertyChanged(nameof(PuedeGuardarComoPresupuesto));
        OnPropertyChanged(nameof(PuedeGuardarComoLista));
        GuardarComoPresupuestoCommand.NotifyCanExecuteChanged();
        GuardarComoListaCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Lo invoca el scope de la pantalla al salir de ella: cancela los accesos a datos pendientes para que no
    /// usen el DbContext ya descartado ni muestren errores en otra pantalla (H-19).
    /// </summary>
    public void Dispose()
    {
        _estadoMantenimiento.Cambio -= OnMantenimientoCambio;
        _accesoDatos.Dispose();
        GC.SuppressFinalize(this);
    }
}
