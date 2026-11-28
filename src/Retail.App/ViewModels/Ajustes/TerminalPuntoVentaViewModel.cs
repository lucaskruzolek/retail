using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.Services;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Subsección "Puntos de venta por terminal" de Ajustes (FE-10, FE-36): el Gerente asigna a cada terminal activa el punto
/// de venta fiscal de ARCA con el que factura. Avisa qué terminales no podrán cobrar cuando la facturación está activa.
/// </summary>
public partial class TerminalPuntoVentaViewModel : ObservableObject
{
    private readonly ITerminalService _terminales;
    private readonly ICurrentUserSession _session;
    private readonly ILogger _logger;

    public TerminalPuntoVentaViewModel(ITerminalService terminales, ICurrentUserSession session, ILogger? logger = null)
    {
        _terminales = terminales ?? throw new ArgumentNullException(nameof(terminales));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? NullLogger.Instance;
    }

    public bool Visible => _session.EsGerente;

    public ObservableCollection<TerminalFilaViewModel> Terminales { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayTerminalesSinPuntoVenta))]
    private bool _facturacionActiva;

    [ObservableProperty]
    private string? _mensajeCarga;

    /// <summary>Hay facturación activa y alguna terminal sin punto de venta: esa terminal no podrá cobrar (FE-10).</summary>
    public bool HayTerminalesSinPuntoVenta => FacturacionActiva && Terminales.Any(t => t.PuntoVentaGuardado is null);

    /// <summary>Informa el estado de la facturación (se conoce al cargar los datos fiscales o al guardarlos).</summary>
    public void InformarFacturacion(bool activa)
    {
        FacturacionActiva = activa;
        foreach (var fila in Terminales)
        {
            fila.FacturacionActiva = activa;
        }
    }

    public async Task CargarAsync()
    {
        if (!Visible)
        {
            return;
        }

        try
        {
            var terminales = await _terminales.ListarAsync();
            Terminales.Clear();
            foreach (var terminal in terminales ?? [])
            {
                Terminales.Add(new TerminalFilaViewModel(terminal, AsignarAsync) { FacturacionActiva = FacturacionActiva });
            }

            MensajeCarga = null;
            OnPropertyChanged(nameof(HayTerminalesSinPuntoVenta));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron leer las terminales.");
            MensajeCarga = "No se pudieron leer las terminales.";
        }
    }

    private async Task AsignarAsync(TerminalFilaViewModel fila, int puntoVenta)
    {
        if (_session.IdUsuario is not int idActor)
        {
            return;
        }

        try
        {
            var actualizada = await _terminales.AsignarPuntoVentaAsync(idActor, fila.Id, puntoVenta);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "El usuario {IdUsuario} asignó el punto de venta {PuntoVenta} a la terminal {IdTerminal}.",
                    idActor,
                    puntoVenta,
                    fila.Id);
            }

            fila.RegistrarAsignacion(actualizada?.PuntoVenta ?? puntoVenta);
            OnPropertyChanged(nameof(HayTerminalesSinPuntoVenta));
        }
        catch (Exception ex) when (ex is DomainException or OperacionNoAutorizadaException)
        {
            fila.MostrarMensaje(ex.Message, esError: true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo asignar el punto de venta a la terminal {IdTerminal}.", fila.Id);
            fila.MostrarMensaje("No se pudo asignar el punto de venta. Intente nuevamente.", esError: true);
        }
    }
}
