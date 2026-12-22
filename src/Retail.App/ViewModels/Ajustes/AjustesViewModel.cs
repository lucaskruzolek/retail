using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Services;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Pantalla de Ajustes. Permite elegir el tema claro/oscuro, si el ticket se imprime por defecto al cobrar, consultar la documentación y, solo el Gerente, la política
/// global de redondeo del precio de venta (D-38).
/// </summary>
public partial class AjustesViewModel : ObservableObject
{
    // Precio de ejemplo de la vista previa: el mismo que documenta RedondeoPrecioEnum.
    private const decimal PrecioEjemplo = 1663.40m;

    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    private readonly IServicioTema _servicioTema;
    private readonly IPreferenciasUsuario _preferencias;
    private readonly IAyudaDialogService? _ayudaDialogService;
    private readonly IConfiguracionComercialService? _configuracionComercial;
    private readonly ICurrentUserSession? _session;
    private readonly ILogger<AjustesViewModel> _logger;

    public AjustesViewModel(
        IServicioTema servicioTema,
        IPreferenciasUsuario preferencias,
        IAyudaDialogService? ayudaDialogService = null,
        IConfiguracionComercialService? configuracionComercial = null,
        ICurrentUserSession? session = null,
        ITerminalService? terminales = null,
        IEscalaMonotributoService? escalasMonotributo = null,
        IActualizacionService? actualizaciones = null,
        IActualizacionDialogService? dialogosActualizacion = null,
        TimeProvider? reloj = null,
        ILogger<AjustesViewModel>? logger = null)
    {
        _servicioTema = servicioTema ?? throw new ArgumentNullException(nameof(servicioTema));
        _preferencias = preferencias ?? throw new ArgumentNullException(nameof(preferencias));
        _ayudaDialogService = ayudaDialogService;
        _configuracionComercial = configuracionComercial;
        _session = session;
        _logger = logger ?? NullLogger<AjustesViewModel>.Instance;

        // Facturación electrónica (módulo 5.2): solo existe si hay servicios y sesión; cada sección decide si se muestra.
        if (configuracionComercial is not null && session is not null)
        {
            DatosFiscales = new DatosFiscalesViewModel(configuracionComercial, session, _logger);
            DatosFiscales.DatosGuardados += async (_, activa) =>
            {
                PuntosVenta?.InformarFacturacion(activa);

                // Si el Gerente acaba de pasar el comercio a Monotributo, las tarjetas aparecen sin reiniciar.
                await ActualizarEmisorMonotributoAsync();
            };

            // Módulo 5.7: el perfil del monotributo declarado (MM-06) y la escala de categorías (MM-03).
            PerfilMonotributo = new PerfilMonotributoViewModel(configuracionComercial, session, _logger);
            if (escalasMonotributo is not null)
            {
                EscalaMonotributo = new EscalaMonotributoViewModel(escalasMonotributo, session, _logger);
            }
        }

        if (terminales is not null && session is not null)
        {
            PuntosVenta = new TerminalPuntoVentaViewModel(terminales, session, _logger);
        }

        // Actualizaciones automáticas (Track 6.8): solo existe si hay servicio (la función puede no estar configurada) y sesión.
        if (actualizaciones is not null && session is not null)
        {
            Actualizaciones = new ActualizacionesViewModel(
                actualizaciones,
                session,
                dialogosActualizacion ?? new ActualizacionDialogService(),
                reloj,
                _logger);
        }

        // Se asigna el campo (no la propiedad) para no volver a aplicar ni guardar el tema que ya está vigente.
        _temaOscuro = _preferencias.Tema == TemaVisual.Oscuro;
        _imprimirTicketMarcado = _preferencias.ImprimirTicketPorDefecto;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemaClaro))]
    private bool _temaOscuro;

    /// <summary>
    /// Espejo de <see cref="TemaOscuro"/> para la opción "Claro" del selector: las dos opciones son un par excluyente,
    /// cada una enlazada a su propia propiedad.
    /// </summary>
    public bool TemaClaro
    {
        get => !TemaOscuro;
        set => TemaOscuro = !value;
    }

    partial void OnTemaOscuroChanged(bool value)
    {
        var tema = value ? TemaVisual.Oscuro : TemaVisual.Claro;

        _preferencias.Tema = tema;
        _servicioTema.Aplicar(tema);
        _preferencias.Guardar();
    }

    /// <summary>Estado inicial del check <i>Imprimir ticket</i> del cobro en este equipo; se guarda al elegir.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ImprimirTicketDesmarcado))]
    private bool _imprimirTicketMarcado;

    /// <summary>Espejo de <see cref="ImprimirTicketMarcado"/> para la opción "Desmarcado" del selector.</summary>
    public bool ImprimirTicketDesmarcado
    {
        get => !ImprimirTicketMarcado;
        set => ImprimirTicketMarcado = !value;
    }

    partial void OnImprimirTicketMarcadoChanged(bool value)
    {
        _preferencias.ImprimirTicketPorDefecto = value;
        _preferencias.Guardar();
    }

    [RelayCommand]
    private void AbrirManualPdf()
    {
        _ayudaDialogService?.AbrirManualPdf();
    }

    [RelayCommand]
    private void AbrirCentroAyuda()
    {
        _ayudaDialogService?.MostrarCentroAyuda();
    }

    // ------------------------------------------------------------------ Precios (D-38)

    /// <summary>La sección de precios se muestra solo al Gerente: el redondeo cambia los precios de todo el comercio.</summary>
    public bool MostrarPrecios => _configuracionComercial is not null && _session?.EsGerente == true;

    public IReadOnlyList<OpcionRedondeoPrecio> OpcionesRedondeo { get; } = OpcionRedondeoPrecio.Todas;

    /// <summary>Política elegida en el selector; se guarda recién con <see cref="AplicarRedondeoCommand"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploRedondeo))]
    [NotifyPropertyChangedFor(nameof(HayCambioDeRedondeo))]
    [NotifyCanExecuteChangedFor(nameof(AplicarRedondeoCommand))]
    private OpcionRedondeoPrecio? _redondeoSeleccionado;

    /// <summary>Política guardada en la base, para saber si el selector tiene un cambio sin aplicar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayCambioDeRedondeo))]
    [NotifyCanExecuteChangedFor(nameof(AplicarRedondeoCommand))]
    private OpcionRedondeoPrecio? _redondeoGuardado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AplicarRedondeoCommand))]
    private bool _estaGuardandoRedondeo;

    /// <summary>Resultado de la última operación sobre el redondeo (confirmación o error), para mostrar bajo el selector.</summary>
    [ObservableProperty]
    private string? _mensajeRedondeo;

    [ObservableProperty]
    private bool _mensajeRedondeoEsError;

    public bool HayCambioDeRedondeo => RedondeoSeleccionado is not null && RedondeoSeleccionado != RedondeoGuardado;

    /// <summary>Vista previa de la política elegida sobre un precio de ejemplo: "$ 1.663,40 → $ 1.670".</summary>
    public string EjemploRedondeo
    {
        get
        {
            if (RedondeoSeleccionado is null)
            {
                return string.Empty;
            }

            var redondeado = ReglasMonetarias.RedondearPrecio(PrecioEjemplo, RedondeoSeleccionado.Valor, minimo: 0m);
            return $"Ejemplo: {PrecioEjemplo.ToString("$ #,##0.00", CulturaArgentina)} → {redondeado.ToString("$ #,##0", CulturaArgentina)}";
        }
    }

    // ------------------------------------------------------------------ Markup predeterminado

    /// <summary>
    /// Markup predeterminado en texto con el formato es-AR del usuario ("40,00"); se interpreta al aplicar, igual que el
    /// tope de facturación. Es un valor sugerido: no pasa por la política de redondeo, que es solo de precios.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AplicarGananciaPredeterminadaCommand))]
    private string _porcentajeGananciaTexto = string.Empty;

    /// <summary>Valor guardado en la base, para saber si el campo tiene un cambio sin aplicar.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AplicarGananciaPredeterminadaCommand))]
    private decimal? _porcentajeGananciaGuardado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AplicarGananciaPredeterminadaCommand))]
    private bool _estaGuardandoGanancia;

    /// <summary>Resultado de la última operación sobre el markup (confirmación o error), para mostrar bajo el campo.</summary>
    [ObservableProperty]
    private string? _mensajeGanancia;

    [ObservableProperty]
    private bool _mensajeGananciaEsError;

    private bool PuedeAplicarGanancia()
    {
        return !EstaGuardandoGanancia
            && decimal.TryParse(PorcentajeGananciaTexto, NumberStyles.Number, CulturaArgentina, out var porcentaje)
            && porcentaje != PorcentajeGananciaGuardado;
    }

    private async Task CargarGananciaPredeterminadaAsync()
    {
        if (!MostrarPrecios || _configuracionComercial is null)
        {
            return;
        }

        try
        {
            var vigente = await _configuracionComercial.ObtenerPorcentajeGananciaPredeterminadoAsync();
            PorcentajeGananciaGuardado = vigente;
            PorcentajeGananciaTexto = vigente.ToString("N2", CulturaArgentina);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer el porcentaje de ganancia predeterminado.");
            MostrarMensajeGanancia("No se pudo leer el porcentaje de ganancia predeterminado.", esError: true);
        }
    }

    [RelayCommand(CanExecute = nameof(PuedeAplicarGanancia))]
    private async Task AplicarGananciaPredeterminadaAsync()
    {
        if (_configuracionComercial is null || _session?.IdUsuario is not int idActor)
        {
            return;
        }

        if (!decimal.TryParse(PorcentajeGananciaTexto, NumberStyles.Number, CulturaArgentina, out var nuevo))
        {
            MostrarMensajeGanancia("Ingrese un porcentaje válido, por ejemplo 40,00.", esError: true);
            return;
        }

        EstaGuardandoGanancia = true;
        try
        {
            var anterior = PorcentajeGananciaGuardado;
            await _configuracionComercial.CambiarPorcentajeGananciaPredeterminadoAsync(idActor, nuevo);

            // Auditoría: cambia el valor con el que se precargan los artículos nuevos de todo el comercio.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "El usuario {IdUsuario} cambió el porcentaje de ganancia predeterminado de {Anterior} a {Nuevo}.",
                    idActor,
                    anterior,
                    nuevo);
            }

            PorcentajeGananciaGuardado = nuevo;
            MostrarMensajeGanancia(
                "Guardado. Se precarga en el alta de artículos y en la incorporación desde catálogos; los artículos existentes no cambian.",
                esError: false);
        }
        catch (Exception ex) when (ex is OperacionNoAutorizadaException or DomainException)
        {
            MostrarMensajeGanancia(ex.Message, esError: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo guardar el porcentaje de ganancia predeterminado.");
            MostrarMensajeGanancia("No se pudo guardar el porcentaje de ganancia. Intente nuevamente.", esError: true);
        }
        finally
        {
            EstaGuardandoGanancia = false;
        }
    }

    private void MostrarMensajeGanancia(string mensaje, bool esError)
    {
        MensajeGanancia = mensaje;
        MensajeGananciaEsError = esError;
    }

    // ------------------------------------------------------------------ Facturación electrónica (módulo 5.2)

    /// <summary>Datos fiscales del comercio (condición, CUIT, tope). Nulo si no hay servicio o sesión.</summary>
    public DatosFiscalesViewModel? DatosFiscales { get; }

    /// <summary>Puntos de venta por terminal. Nulo si no hay servicio de terminales o sesión.</summary>
    public TerminalPuntoVentaViewModel? PuntosVenta { get; }

    /// <summary>Perfil declarado del monotributo (MM-06). Nulo si no hay servicio o sesión; visible solo con emisor Monotributo.</summary>
    public PerfilMonotributoViewModel? PerfilMonotributo { get; }

    /// <summary>Escala de categorías del monotributo (MM-03). Nulo si no hay servicio; visible solo con emisor Monotributo.</summary>
    public EscalaMonotributoViewModel? EscalaMonotributo { get; }

    /// <summary>Versión instalada y actualización aprobable (AU-9). Nulo si no hay servicio o sesión; visible solo para el Gerente.</summary>
    public ActualizacionesViewModel? Actualizaciones { get; }

    public bool MostrarFacturacion => DatosFiscales?.Visible == true;

    public bool MostrarPuntosVenta => PuntosVenta?.Visible == true;

    /// <summary>Lee la política vigente y los datos de facturación. Solo carga lo que el usuario (Gerente) puede ver.</summary>
    [RelayCommand]
    public async Task CargarAsync()
    {
        await CargarRedondeoAsync();
        await CargarGananciaPredeterminadaAsync();

        if (DatosFiscales is not null)
        {
            await DatosFiscales.CargarAsync();
            PuntosVenta?.InformarFacturacion(DatosFiscales.FacturacionActiva);
            await ActualizarEmisorMonotributoAsync();
        }

        if (PuntosVenta is not null)
        {
            await PuntosVenta.CargarAsync();
            PuntosVenta.InformarFacturacion(DatosFiscales?.FacturacionActiva ?? false);
        }

        if (Actualizaciones is not null)
        {
            await Actualizaciones.CargarAsync();
        }
    }

    /// <summary>
    /// Muestra u oculta las tarjetas del monotributo según la condición fiscal guardada y las carga cuando pasan a verse
    /// (así no se pisa lo que el Gerente está editando si el emisor no cambió).
    /// </summary>
    private async Task ActualizarEmisorMonotributoAsync()
    {
        var esMonotributo = DatosFiscales?.CondicionSeleccionada?.Valor == CondicionFiscalEmisorEnum.Monotributo;

        if (PerfilMonotributo is not null)
        {
            var cambio = PerfilMonotributo.EsMonotributo != esMonotributo;
            PerfilMonotributo.EsMonotributo = esMonotributo;
            if (cambio)
            {
                await PerfilMonotributo.CargarAsync();
            }
        }

        if (EscalaMonotributo is not null)
        {
            var cambio = EscalaMonotributo.EsMonotributo != esMonotributo;
            EscalaMonotributo.EsMonotributo = esMonotributo;
            if (cambio)
            {
                await EscalaMonotributo.CargarAsync();
            }
        }
    }

    private async Task CargarRedondeoAsync()
    {
        if (!MostrarPrecios || _configuracionComercial is null)
        {
            return;
        }

        try
        {
            var vigente = await _configuracionComercial.ObtenerRedondeoPrecioAsync();
            RedondeoGuardado = OpcionesRedondeo.First(o => o.Valor == vigente);
            RedondeoSeleccionado = RedondeoGuardado;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer la política de redondeo de precios.");
            MostrarMensajeRedondeo("No se pudo leer la política de redondeo de precios.", esError: true);
        }
    }

    private bool PuedeAplicarRedondeo() => HayCambioDeRedondeo && !EstaGuardandoRedondeo;

    [RelayCommand(CanExecute = nameof(PuedeAplicarRedondeo))]
    private async Task AplicarRedondeoAsync()
    {
        if (_configuracionComercial is null || _session?.IdUsuario is not int idActor || RedondeoSeleccionado is not { } elegido)
        {
            return;
        }

        EstaGuardandoRedondeo = true;
        try
        {
            var anterior = RedondeoGuardado?.Valor;
            var nuevo = elegido.Valor;
            await _configuracionComercial.CambiarRedondeoPrecioAsync(idActor, nuevo);

            // Auditoría: cambia los precios que calculará todo el sistema a partir de ahora.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "El usuario {IdUsuario} cambió el redondeo de precios de {Anterior} a {Nuevo}.",
                    idActor,
                    anterior,
                    nuevo);
            }

            RedondeoGuardado = elegido;
            MostrarMensajeRedondeo(
                "Guardado. Rige para los próximos recálculos de precio (alta o edición de artículos, compras e importaciones); los precios actuales no cambian.",
                esError: false);
        }
        catch (OperacionNoAutorizadaException ex)
        {
            MostrarMensajeRedondeo(ex.Message, esError: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo guardar la política de redondeo de precios.");
            MostrarMensajeRedondeo("No se pudo guardar la política de redondeo. Intente nuevamente.", esError: true);
        }
        finally
        {
            EstaGuardandoRedondeo = false;
        }
    }

    private void MostrarMensajeRedondeo(string mensaje, bool esError)
    {
        MensajeRedondeo = mensaje;
        MensajeRedondeoEsError = esError;
    }
}
