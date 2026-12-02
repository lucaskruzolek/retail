using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Services;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Tarjeta "Escala de categorías del monotributo" de Ajustes (Módulo 5.7, MM-03 a MM-05 y MM-17): muestra la escala
/// vigente, avisa si está desactualizada y permite editar los valores de cualquier escala o crear una nueva a partir de
/// la vigente. Ningún valor del régimen vive en el código: ARCA los actualiza dos veces por año y el Gerente los carga
/// acá. Solo la ve el Gerente de un comercio Monotributo.
/// </summary>
public partial class EscalaMonotributoViewModel : ObservableObject
{
    /// <summary>Antigüedad, en meses, a partir de la cual la escala vigente se considera desactualizada (MM-17).</summary>
    private const int MesesDeVigenciaDeLaEscala = 6;

    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    private readonly IEscalaMonotributoService _escalas;
    private readonly ICurrentUserSession _session;
    private readonly TimeProvider _reloj;
    private readonly ILogger _logger;

    private IReadOnlyList<EscalaMonotributoDto> _historial = [];

    public EscalaMonotributoViewModel(
        IEscalaMonotributoService escalas,
        ICurrentUserSession session,
        ILogger? logger = null,
        TimeProvider? reloj = null)
    {
        _escalas = escalas ?? throw new ArgumentNullException(nameof(escalas));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _reloj = reloj ?? TimeProvider.System;
        _logger = logger ?? NullLogger.Instance;
        _fechaNueva = Hoy().ToDateTime(TimeOnly.MinValue);
    }

    /// <summary>El emisor del comercio es Monotributo. Lo informa Ajustes al cargar y al guardar los datos fiscales.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Visible))]
    private bool _esMonotributo;

    /// <summary>La tarjeta existe solo para el Gerente de un comercio Monotributo.</summary>
    public bool Visible => EsMonotributo && _session.EsGerente;

    /// <summary>Escalas del historial, de la más reciente a la más antigua.</summary>
    public ObservableCollection<OpcionEscalaMonotributo> Opciones { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private OpcionEscalaMonotributo? _escalaSeleccionada;

    /// <summary>Las once categorías de la escala elegida, de la A a la K.</summary>
    public ObservableCollection<CategoriaMonotributoFilaViewModel> Filas { get; } = [];

    [ObservableProperty]
    private string _precioUnitarioMaximo = string.Empty;

    /// <summary>Porcentaje de compras para la causal de exclusión; vacío = sin control (MM-14).</summary>
    [ObservableProperty]
    private string _porcentajeCompras = string.Empty;

    [ObservableProperty]
    private string _fuente = string.Empty;

    // ------------------------------------------------------------------ Encabezado: escala vigente

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayVigente))]
    private string _vigenteDesdeTexto = string.Empty;

    [ObservableProperty]
    private string _fuenteVigente = string.Empty;

    [ObservableProperty]
    private bool _escalaDesactualizada;

    public bool HayVigente => VigenteDesdeTexto.Length > 0;

    /// <summary>Aviso de MM-17: ARCA actualiza la escala en febrero y agosto.</summary>
    public string AvisoDesactualizada { get; } = "La escala tiene más de 6 meses. ARCA la actualiza en febrero y agosto: cargá la nueva.";

    // ------------------------------------------------------------------ Escala nueva

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CrearNuevaCommand))]
    private bool _creandoNueva;

    /// <summary>Fecha de vigencia de la escala nueva; la elige el Gerente con el calendario.</summary>
    [ObservableProperty]
    private DateTime _fechaNueva;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    [NotifyCanExecuteChangedFor(nameof(CrearNuevaCommand))]
    private bool _estaOcupado;

    [ObservableProperty]
    private string? _mensaje;

    [ObservableProperty]
    private bool _mensajeEsError;

    /// <summary>Lee la escala vigente y el historial. Solo si la tarjeta es visible.</summary>
    public async Task CargarAsync()
    {
        if (!Visible || _session.IdUsuario is not int idActor)
        {
            return;
        }

        try
        {
            await RecargarAsync(idActor, idSeleccionar: null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer la escala del monotributo.");
            MostrarMensaje("No se pudo leer la escala del monotributo.", esError: true);
        }
    }

    partial void OnEscalaSeleccionadaChanged(OpcionEscalaMonotributo? value)
    {
        Filas.Clear();
        if (value is null)
        {
            PrecioUnitarioMaximo = string.Empty;
            PorcentajeCompras = string.Empty;
            Fuente = string.Empty;
            return;
        }

        var escala = _historial.First(e => e.Id == value.Id);
        foreach (var categoria in escala.Categorias.OrderBy(c => c.Letra))
        {
            Filas.Add(new CategoriaMonotributoFilaViewModel(categoria));
        }

        PrecioUnitarioMaximo = escala.PrecioUnitarioMaximo.ToString("N2", CulturaArgentina);
        PorcentajeCompras = escala.PorcentajeComprasExclusion is decimal porcentaje
            ? PerfilMonotributoViewModel.FormatearNumero(porcentaje)
            : string.Empty;
        Fuente = escala.Fuente;
    }

    private bool PuedeGuardar() => Visible && !EstaOcupado && EscalaSeleccionada is not null;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        if (_session.IdUsuario is not int idActor || EscalaSeleccionada is not { } elegida)
        {
            return;
        }

        var dto = ArmarDto();
        if (dto is null)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            await _escalas.ActualizarAsync(idActor, elegida.Id, dto);

            // Auditoría: los valores de la escala deciden la categoría que el sistema le calcula al comercio.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("El usuario {IdUsuario} actualizó la escala del monotributo {IdEscala}.", idActor, elegida.Id);
            }

            await RecargarAsync(idActor, elegida.Id);
            MostrarMensaje("Escala guardada.", esError: false);
        }
        catch (Exception ex)
        {
            ManejarError(ex, "No se pudo guardar la escala del monotributo.");
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    [RelayCommand]
    private void MostrarNueva()
    {
        var vigente = _historial.OrderByDescending(e => e.VigenteDesde).FirstOrDefault(e => e.VigenteDesde <= Hoy());

        // Propone la fecha de la próxima actualización de ARCA (febrero o agosto): seis meses después de la vigente.
        FechaNueva = (vigente is null ? Hoy() : vigente.VigenteDesde.AddMonths(MesesDeVigenciaDeLaEscala)).ToDateTime(TimeOnly.MinValue);
        Mensaje = null;
        CreandoNueva = true;
    }

    [RelayCommand]
    private void CancelarNueva()
    {
        CreandoNueva = false;
    }

    private bool PuedeCrearNueva() => Visible && CreandoNueva && !EstaOcupado;

    [RelayCommand(CanExecute = nameof(PuedeCrearNueva))]
    private async Task CrearNuevaAsync()
    {
        if (_session.IdUsuario is not int idActor)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            var creada = await _escalas.CrearDesdeVigenteAsync(idActor, DateOnly.FromDateTime(FechaNueva));

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "El usuario {IdUsuario} creó la escala del monotributo vigente desde {VigenteDesde:yyyy-MM-dd}.",
                    idActor,
                    creada.VigenteDesde);
            }

            CreandoNueva = false;
            await RecargarAsync(idActor, creada.Id);
            MostrarMensaje("Escala creada con los valores de la vigente. Edite lo que cambió y guarde.", esError: false);
        }
        catch (Exception ex)
        {
            ManejarError(ex, "No se pudo crear la escala del monotributo.");
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    /// <summary>Vuelve a leer el historial y deja elegida la escala pedida (o la vigente si no se pide ninguna).</summary>
    private async Task RecargarAsync(int idActor, int? idSeleccionar)
    {
        var vigente = await _escalas.ObtenerVigenteAsync(idActor);
        var historial = await _escalas.ListarAsync(idActor);

        _historial = [.. historial.OrderByDescending(e => e.VigenteDesde)];

        VigenteDesdeTexto = vigente is null ? string.Empty : "Vigente desde " + vigente.VigenteDesde.ToString("dd/MM/yyyy", CulturaArgentina);
        FuenteVigente = vigente?.Fuente ?? string.Empty;
        EscalaDesactualizada = vigente is not null && Hoy() > vigente.VigenteDesde.AddMonths(MesesDeVigenciaDeLaEscala);

        Opciones.Clear();
        foreach (var escala in _historial)
        {
            var texto = escala.VigenteDesde.ToString("dd/MM/yyyy", CulturaArgentina) + (escala.Id == vigente?.Id ? " (vigente)" : string.Empty);
            Opciones.Add(new OpcionEscalaMonotributo(escala.Id, texto));
        }

        var idElegido = idSeleccionar ?? vigente?.Id;
        EscalaSeleccionada = Opciones.FirstOrDefault(o => o.Id == idElegido) ?? Opciones.FirstOrDefault();
    }

    /// <summary>Convierte lo escrito en el DTO del servicio; <c>null</c> (con el mensaje ya mostrado) si algo no es un número.</summary>
    private ActualizarEscalaMonotributoDto? ArmarDto()
    {
        var categorias = new List<CategoriaMonotributoDto>(Filas.Count);
        foreach (var fila in Filas)
        {
            var categoria = fila.ADto();
            if (categoria is null)
            {
                MostrarMensaje($"Revise la categoría {fila.Letra}: todos sus valores deben ser números.", esError: true);
                return null;
            }

            categorias.Add(categoria);
        }

        if (!PerfilMonotributoViewModel.TryLeer(PrecioUnitarioMaximo, out var precioMaximo))
        {
            MostrarMensaje("Ingrese el precio unitario máximo como un importe, por ejemplo 716.840,77.", esError: true);
            return null;
        }

        decimal? porcentaje = null;
        if (!string.IsNullOrWhiteSpace(PorcentajeCompras))
        {
            if (!PerfilMonotributoViewModel.TryLeer(PorcentajeCompras, out var valor))
            {
                MostrarMensaje("Ingrese el porcentaje de compras como un número, o déjelo vacío para no controlarlo.", esError: true);
                return null;
            }

            porcentaje = valor;
        }

        return new ActualizarEscalaMonotributoDto
        {
            Fuente = Fuente.Trim(),
            PrecioUnitarioMaximo = precioMaximo,
            PorcentajeComprasExclusion = porcentaje,
            Categorias = categorias,
        };
    }

    private void ManejarError(Exception ex, string mensajeGenerico)
    {
        switch (ex)
        {
            case ValidationException validacion:
                MostrarMensaje(
                    validacion.Errors.Any() ? string.Join("\n", validacion.Errors.Select(e => e.ErrorMessage).Distinct()) : validacion.Message,
                    esError: true);
                break;
            case DomainException or OperacionNoAutorizadaException:
                MostrarMensaje(ex.Message, esError: true);
                break;
            default:
                _logger.LogError(ex, "{Mensaje}", mensajeGenerico);
                MostrarMensaje(mensajeGenerico + " Intente nuevamente.", esError: true);
                break;
        }
    }

    private DateOnly Hoy()
    {
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_reloj.GetUtcNow(), _reloj.LocalTimeZone).DateTime);
    }

    private void MostrarMensaje(string mensaje, bool esError)
    {
        Mensaje = mensaje;
        MensajeEsError = esError;
    }
}
