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
/// Tarjeta "Monotributo" de Ajustes (Módulo 5.7, MM-06): la categoría en la que el comercio está inscripto y los tres
/// parámetros que ninguna operación del sistema produce (superficie, energía y alquileres). Solo la ve y la edita el
/// Gerente, y solo si el emisor es Monotributo (MM-01).
/// </summary>
public partial class PerfilMonotributoViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    private readonly IConfiguracionComercialService _configuracionComercial;
    private readonly ICurrentUserSession _session;
    private readonly ILogger _logger;

    public PerfilMonotributoViewModel(
        IConfiguracionComercialService configuracionComercial,
        ICurrentUserSession session,
        ILogger? logger = null)
    {
        _configuracionComercial = configuracionComercial ?? throw new ArgumentNullException(nameof(configuracionComercial));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Letras de la A a la K, en el orden del selector.</summary>
    public IReadOnlyList<string> Categorias { get; } = [.. "ABCDEFGHIJK".Select(letra => letra.ToString())];

    /// <summary>El emisor del comercio es Monotributo. Lo informa Ajustes al cargar y al guardar los datos fiscales.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Visible))]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool _esMonotributo;

    /// <summary>La tarjeta existe solo para el Gerente de un comercio Monotributo.</summary>
    public bool Visible => EsMonotributo && _session.EsGerente;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private string? _categoriaSeleccionada;

    /// <summary>Superficie en texto con el formato es-AR del usuario ("120,5"); se interpreta al guardar.</summary>
    [ObservableProperty]
    private string _superficie = string.Empty;

    [ObservableProperty]
    private string _energia = string.Empty;

    [ObservableProperty]
    private string _alquileres = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool _estaGuardando;

    [ObservableProperty]
    private string? _mensaje;

    [ObservableProperty]
    private bool _mensajeEsError;

    /// <summary>Lee el perfil declarado. Solo si la tarjeta es visible.</summary>
    public async Task CargarAsync()
    {
        if (!Visible)
        {
            return;
        }

        try
        {
            var perfil = await _configuracionComercial.ObtenerPerfilMonotributoAsync();
            if (perfil is null)
            {
                return;
            }

            CategoriaSeleccionada = perfil.Categoria.ToString();
            Superficie = FormatearNumero(perfil.SuperficieM2);
            Energia = FormatearNumero(perfil.EnergiaKwh);
            Alquileres = perfil.Alquileres.ToString("N2", CulturaArgentina);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer el perfil del monotributo.");
            MostrarMensaje("No se pudo leer el perfil del monotributo.", esError: true);
        }
    }

    private bool PuedeGuardar() => Visible && !EstaGuardando && CategoriaSeleccionada is not null;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        if (_session.IdUsuario is not int idActor || CategoriaSeleccionada is not { Length: 1 } categoria)
        {
            return;
        }

        if (!TryLeer(Superficie, out var superficie)
            || !TryLeer(Energia, out var energia)
            || !TryLeer(Alquileres, out var alquileres))
        {
            MostrarMensaje("Ingrese la superficie, la energía y los alquileres como números, por ejemplo 120,5.", esError: true);
            return;
        }

        EstaGuardando = true;
        try
        {
            await _configuracionComercial.CambiarPerfilMonotributoAsync(
                idActor,
                new PerfilMonotributoDto(categoria[0], superficie, energia, alquileres));

            // Auditoría: el perfil declarado define contra qué categoría se mide la facturación.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("El usuario {IdUsuario} cambió el perfil del monotributo (categoría {Categoria}).", idActor, categoria);
            }

            MostrarMensaje("Perfil del monotributo guardado.", esError: false);
        }
        catch (ValidationException ex)
        {
            MostrarMensaje(
                ex.Errors.Any() ? string.Join("\n", ex.Errors.Select(e => e.ErrorMessage).Distinct()) : ex.Message,
                esError: true);
        }
        catch (Exception ex) when (ex is DomainException or OperacionNoAutorizadaException)
        {
            MostrarMensaje(ex.Message, esError: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo guardar el perfil del monotributo.");
            MostrarMensaje("No se pudo guardar el perfil del monotributo. Intente nuevamente.", esError: true);
        }
        finally
        {
            EstaGuardando = false;
        }
    }

    internal static bool TryLeer(string texto, out decimal valor)
    {
        return decimal.TryParse(texto, NumberStyles.Number, CulturaArgentina, out valor);
    }

    internal static string FormatearNumero(decimal valor)
    {
        return valor.ToString("#,##0.##", CulturaArgentina);
    }

    private void MostrarMensaje(string mensaje, bool esError)
    {
        Mensaje = mensaje;
        MensajeEsError = esError;
    }
}
