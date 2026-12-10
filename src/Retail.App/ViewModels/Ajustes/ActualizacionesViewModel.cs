using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Services;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Tarjeta "Actualizaciones" de Ajustes (Track 6.8, AU-9, AU-15, AU-16): muestra la versión de esta PC (el servidor) y la que
/// ofrece el canal, deja al Gerente aprobarla para esta noche o ahora, cancelar la aprobación pendiente y ver el historial.
/// Solo la ve el Gerente.
/// </summary>
public partial class ActualizacionesViewModel : ObservableObject
{
    private const int CantidadHistorial = 10;

    // "Actualizar ahora" no corta a nadie (AU-15): da un margen para que el aviso de mantenimiento llegue a las terminales.
    private static readonly TimeSpan MargenActualizarAhora = TimeSpan.FromMinutes(5);

    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    private readonly IActualizacionService _actualizaciones;
    private readonly ICurrentUserSession _session;
    private readonly IActualizacionDialogService _dialogos;
    private readonly TimeProvider _reloj;
    private readonly ILogger _logger;

    public ActualizacionesViewModel(
        IActualizacionService actualizaciones,
        ICurrentUserSession session,
        IActualizacionDialogService dialogos,
        TimeProvider? reloj = null,
        ILogger? logger = null)
    {
        _actualizaciones = actualizaciones ?? throw new ArgumentNullException(nameof(actualizaciones));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>La tarjeta existe solo para el Gerente (AU-9).</summary>
    public bool Visible => _session.EsGerente;

    /// <summary>Horas del selector de "esta noche", cada media hora.</summary>
    public IReadOnlyList<TimeOnly> HorasDisponibles { get; } =
        [.. Enumerable.Range(0, 48).Select(i => new TimeOnly(i / 2, i % 2 * 30))];

    [ObservableProperty]
    private TimeOnly _horaSeleccionada = new(22, 0);

    public ObservableCollection<RegistroActualizacionFilaViewModel> Historial { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VersionInstalada))]
    [NotifyPropertyChangedFor(nameof(HayVersionNueva))]
    [NotifyPropertyChangedFor(nameof(EstaAlDia))]
    [NotifyPropertyChangedFor(nameof(PuedeAprobar))]
    [NotifyPropertyChangedFor(nameof(TextoDisponible))]
    [NotifyPropertyChangedFor(nameof(Notas))]
    [NotifyPropertyChangedFor(nameof(RequiereMigrar))]
    private ActualizacionDisponibleDto? _disponible;

    /// <summary>Aprobación vigente (estado Aprobada) del historial, si hay una.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayAprobacionPendiente))]
    [NotifyPropertyChangedFor(nameof(PuedeAprobar))]
    [NotifyCanExecuteChangedFor(nameof(CancelarCommand))]
    private RegistroActualizacionFilaViewModel? _pendiente;

    /// <summary>Por qué no se pudo mostrar el estado (sin configurar, sin red, manifiesto inválido).</summary>
    [ObservableProperty]
    private string? _mensajeEstado;

    /// <summary>El mensaje es una advertencia o un error (color de peligro), no un simple dato.</summary>
    [ObservableProperty]
    private bool _mensajeEstadoEsAdvertencia;

    [ObservableProperty]
    private string? _mensajeHistorial;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CargarCommand))]
    [NotifyCanExecuteChangedFor(nameof(ActualizarEstaNocheCommand))]
    [NotifyCanExecuteChangedFor(nameof(ActualizarAhoraCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelarCommand))]
    private bool _estaOcupado;

    public string? VersionInstalada => Disponible?.VersionInstalada;

    public bool HayVersionNueva => Disponible?.HayVersionNueva == true;

    public bool EstaAlDia => Disponible is not null && !Disponible.HayVersionNueva;

    public bool HayAprobacionPendiente => Pendiente is not null;

    /// <summary>Se puede aprobar si hay una versión nueva y no hay otra aprobada esperando (el servicio solo admite una).</summary>
    public bool PuedeAprobar => HayVersionNueva && !HayAprobacionPendiente;

    public string? Notas => string.IsNullOrWhiteSpace(Disponible?.Notas) ? null : Disponible.Notas;

    public bool RequiereMigrar => Disponible?.RequiereMigrar == true;

    /// <summary>"Versión 1.4.0, publicada el 02/12/2026 10:30".</summary>
    public string? TextoDisponible
    {
        get
        {
            if (Disponible is null)
            {
                return null;
            }

            var publicado = Disponible.Publicado.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CulturaArgentina);
            return $"Versión {Disponible.VersionDisponible}, publicada el {publicado}";
        }
    }

    private bool PuedeOperar() => !EstaOcupado;

    private bool PuedeCancelar() => !EstaOcupado && Pendiente is not null;

    /// <summary>Consulta la versión disponible y lee el historial. La llama Ajustes al abrirse y el botón "Buscar de nuevo".</summary>
    [RelayCommand(CanExecute = nameof(PuedeOperar))]
    public async Task CargarAsync()
    {
        if (!Visible)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            await RecargarAsync();
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    /// <summary>Programa la actualización para la próxima vez que sea la hora elegida (hoy, o mañana si ya pasó).</summary>
    [RelayCommand(CanExecute = nameof(PuedeOperar))]
    private async Task ActualizarEstaNocheAsync()
    {
        var fechaUtc = CalcularFechaProgramadaUtc(HoraSeleccionada);
        var hora = HoraSeleccionada.ToString("HH:mm", CulturaArgentina);

        await AprobarAsync(fechaUtc, $"Actualización programada para las {hora}.");
    }

    /// <summary>Programa la actualización dentro de 5 minutos, con el aviso de mantenimiento a las terminales (AU-15).</summary>
    [RelayCommand(CanExecute = nameof(PuedeOperar))]
    private async Task ActualizarAhoraAsync()
    {
        if (Disponible is null)
        {
            return;
        }

        var confirmado = _dialogos.Confirmar(
            "Actualizar ahora",
            $"Las terminales verán un aviso de mantenimiento y no se podrá cobrar desde ese momento.{Environment.NewLine}{Environment.NewLine}" +
            $"La versión {Disponible.VersionDisponible} se aplica cuando todos cierren Retail: no se cierra la sesión de nadie, " +
            $"así que cada cajero debe terminar su venta y salir.{Environment.NewLine}{Environment.NewLine}¿Desea continuar?");

        if (!confirmado)
        {
            return;
        }

        var fechaUtc = _reloj.GetUtcNow().UtcDateTime + MargenActualizarAhora;
        await AprobarAsync(fechaUtc, "Actualización aprobada: las terminales ya reciben el aviso de mantenimiento.");
    }

    [RelayCommand(CanExecute = nameof(PuedeCancelar))]
    private async Task CancelarAsync()
    {
        if (Pendiente is not { } pendiente || _session.IdUsuario is not int idActor)
        {
            return;
        }

        var confirmado = _dialogos.Confirmar(
            "Cancelar actualización",
            $"¿Cancelar la actualización a la versión {pendiente.Version} programada para el {pendiente.Programada}? " +
            "Si ya se avisó a las terminales, el aviso de mantenimiento también se levanta.");

        if (!confirmado)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            await _actualizaciones.CancelarAsync(idActor, pendiente.IdRegistro);
            _dialogos.MostrarAviso("Actualización cancelada.", TipoAvisoFlotanteEnum.Exito);
            await RecargarAsync();
        }
        catch (DomainException ex)
        {
            _dialogos.MostrarError("Cancelar actualización", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo cancelar la actualización {IdRegistro}.", pendiente.IdRegistro);
            _dialogos.MostrarError("Cancelar actualización", "No se pudo cancelar la actualización. Intente nuevamente.");
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    private async Task AprobarAsync(DateTime fechaProgramadaUtc, string avisoExito)
    {
        if (Disponible is not { HayVersionNueva: true } disponible || _session.IdUsuario is not int idActor)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            await _actualizaciones.AprobarAsync(idActor, disponible.VersionDisponible, fechaProgramadaUtc, avisarTerminales: true);

            // Auditoría: corta el servicio de todo el comercio en la hora indicada.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "El usuario {IdUsuario} aprobó la actualización a la versión {Version} para {FechaProgramadaUtc:u}.",
                    idActor,
                    disponible.VersionDisponible,
                    fechaProgramadaUtc);
            }

            _dialogos.MostrarAviso(avisoExito, TipoAvisoFlotanteEnum.Exito);
            await RecargarAsync();
        }
        catch (DomainException ex)
        {
            _dialogos.MostrarError("Aprobar actualización", ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo aprobar la actualización a la versión {Version}.", disponible.VersionDisponible);
            _dialogos.MostrarError("Aprobar actualización", "No se pudo aprobar la actualización. Intente nuevamente.");
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    /// <summary>
    /// Convierte la hora local elegida a UTC: hoy a esa hora y, si ya pasó, mañana. La zona sale del reloj inyectado
    /// para que los tests no dependan de la PC donde corren.
    /// </summary>
    private DateTime CalcularFechaProgramadaUtc(TimeOnly hora)
    {
        var zona = _reloj.LocalTimeZone;
        var ahoraLocal = TimeZoneInfo.ConvertTime(_reloj.GetUtcNow(), zona).DateTime;
        var candidata = DateTime.SpecifyKind(ahoraLocal.Date.Add(hora.ToTimeSpan()), DateTimeKind.Unspecified);

        if (candidata <= ahoraLocal)
        {
            candidata = candidata.AddDays(1);
        }

        // Una hora que no existe por el cambio de horario de verano se corre una hora hacia adelante.
        if (zona.IsInvalidTime(candidata))
        {
            candidata = candidata.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(candidata, zona);
    }

    private async Task RecargarAsync()
    {
        await ConsultarVersionAsync();
        await CargarHistorialAsync();
    }

    private async Task ConsultarVersionAsync()
    {
        Disponible = null;
        MensajeEstado = null;
        MensajeEstadoEsAdvertencia = false;

        try
        {
            var resultado = await _actualizaciones.ConsultarAsync();

            if (resultado is null)
            {
                MensajeEstado = "Las actualizaciones automáticas no están configuradas en esta PC (Actualizaciones:UrlBase).";
                return;
            }

            Disponible = resultado;
        }
        catch (ManifiestoInvalidoException ex)
        {
            // Una firma o un hash que no cierran pueden ser una manipulación: se muestra como advertencia.
            _logger.LogWarning(ex, "El manifiesto de actualizaciones es inválido.");
            MensajeEstado = ex.Message;
            MensajeEstadoEsAdvertencia = true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo consultar el servidor de actualizaciones.");
            MensajeEstado = "No se pudo consultar el servidor de actualizaciones.";
            MensajeEstadoEsAdvertencia = true;
        }
    }

    private async Task CargarHistorialAsync()
    {
        MensajeHistorial = null;

        try
        {
            var registros = await _actualizaciones.ListarAsync(CantidadHistorial);

            Historial.Clear();
            foreach (var registro in registros)
            {
                Historial.Add(new RegistroActualizacionFilaViewModel(registro));
            }

            Pendiente = Historial.FirstOrDefault(f => f.Estado == EstadoActualizacionEnum.Aprobada);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer el historial de actualizaciones.");
            MensajeHistorial = "No se pudo leer el historial de actualizaciones.";
        }
    }
}
