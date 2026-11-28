using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Services;
using Retail.Application.DTOs.Fiscal;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Sección "Facturación electrónica" de Ajustes (FE-02, FE-04, FE-20, FE-31): condición fiscal, CUIT y tope de Consumidor
/// Final anónimo del comercio. Solo la ve y la edita el Gerente. La facturación se activa al cargar el CUIT (FE-31).
/// </summary>
public partial class DatosFiscalesViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    private readonly IConfiguracionComercialService _configuracionComercial;
    private readonly ICurrentUserSession _session;
    private readonly ILogger _logger;

    public DatosFiscalesViewModel(
        IConfiguracionComercialService configuracionComercial,
        ICurrentUserSession session,
        ILogger? logger = null)
    {
        _configuracionComercial = configuracionComercial ?? throw new ArgumentNullException(nameof(configuracionComercial));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Se avisa al guardar, con el nuevo estado de la facturación (para el aviso de terminales sin punto de venta).</summary>
    public event EventHandler<bool>? DatosGuardados;

    /// <summary>Solo el Gerente ve y edita los datos fiscales.</summary>
    public bool Visible => _session.EsGerente;

    public IReadOnlyList<OpcionCondicionFiscal> OpcionesCondicion { get; } = OpcionCondicionFiscal.Todas;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private OpcionCondicionFiscal? _condicionSeleccionada;

    [ObservableProperty]
    private string _cuit = string.Empty;

    /// <summary>Tope en texto con el formato es-AR del usuario ("50.000,00"); se interpreta al guardar.</summary>
    [ObservableProperty]
    private string _tope = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstadoFacturacion))]
    private bool _facturacionActiva;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool _estaGuardando;

    [ObservableProperty]
    private string? _mensaje;

    [ObservableProperty]
    private bool _mensajeEsError;

    public string EstadoFacturacion => FacturacionActiva
        ? "Facturación activa"
        : "Facturación inactiva: cargue el CUIT del comercio para empezar a emitir comprobantes.";

    /// <summary>Lee los datos vigentes. Solo si el usuario es Gerente.</summary>
    public async Task CargarAsync()
    {
        if (!Visible)
        {
            return;
        }

        try
        {
            var datos = await _configuracionComercial.ObtenerDatosFiscalesAsync();
            if (datos is null)
            {
                return;
            }

            AplicarDatos(datos);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron leer los datos fiscales del comercio.");
            MostrarMensaje("No se pudieron leer los datos fiscales del comercio.", esError: true);
        }
    }

    private bool PuedeGuardar() => Visible && !EstaGuardando && CondicionSeleccionada is not null;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        if (_session.IdUsuario is not int idActor || CondicionSeleccionada is not { } condicion)
        {
            return;
        }

        if (!decimal.TryParse(Tope, NumberStyles.Number, CulturaArgentina, out var tope))
        {
            MostrarMensaje("Ingrese el tope para consumidor final anónimo como un importe, por ejemplo 50.000,00.", esError: true);
            return;
        }

        EstaGuardando = true;
        try
        {
            await _configuracionComercial.CambiarDatosFiscalesAsync(
                idActor,
                new CambiarDatosFiscalesDto
                {
                    CondicionFiscalEmisor = condicion.Valor,
                    CuitEmisor = Cuit.Trim(),
                    TopeConsumidorFinalAnonimo = tope,
                });

            // Auditoría: cambia si el comercio factura y bajo qué condición.
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("El usuario {IdUsuario} cambió los datos fiscales del comercio.", idActor);
            }

            // Se relee para mostrar lo que quedó guardado, ya normalizado (CUIT con guiones).
            var guardados = await _configuracionComercial.ObtenerDatosFiscalesAsync();
            if (guardados is not null)
            {
                AplicarDatos(guardados);
            }

            MostrarMensaje("Datos fiscales guardados.", esError: false);
            DatosGuardados?.Invoke(this, FacturacionActiva);
        }
        catch (ValidationException ex)
        {
            MostrarMensaje(
                ex.Errors.Any() ? string.Join("\n", ex.Errors.Select(e => e.ErrorMessage).Distinct()) : ex.Message,
                esError: true);
        }
        catch (Exception ex) when (ex is DomainException or OperacionNoAutorizadaException)
        {
            // Incluye el bloqueo de FE-04: el mensaje del dominio indica resolver los comprobantes en la Consola Fiscal.
            MostrarMensaje(ex.Message, esError: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron guardar los datos fiscales del comercio.");
            MostrarMensaje("No se pudieron guardar los datos fiscales. Intente nuevamente.", esError: true);
        }
        finally
        {
            EstaGuardando = false;
        }
    }

    private void AplicarDatos(DatosFiscalesComercioDto datos)
    {
        CondicionSeleccionada = OpcionesCondicion.First(o => o.Valor == datos.CondicionFiscalEmisor);
        Cuit = FormatearCuit(datos.CuitEmisor);
        Tope = datos.TopeConsumidorFinalAnonimo.ToString("N2", CulturaArgentina);
        FacturacionActiva = datos.FacturacionActiva;
    }

    private static string FormatearCuit(string? cuit)
    {
        return cuit is { Length: 11 } && cuit.All(char.IsDigit)
            ? $"{cuit[..2]}-{cuit[2..10]}-{cuit[10..]}"
            : cuit ?? string.Empty;
    }

    private void MostrarMensaje(string mensaje, bool esError)
    {
        Mensaje = mensaje;
        MensajeEsError = esError;
    }
}
