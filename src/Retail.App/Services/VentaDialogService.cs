using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Ventas;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Common;
using Retail.Application.DTOs.Ventas;
using Retail.Application.Interfaces.Services;

namespace Retail.App.Services;

/// <summary>
/// Implementación concreta de los diálogos de la terminal de mostrador (POS).
/// </summary>
public class VentaDialogService : IVentaDialogService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IAvisoFlotanteService _avisos;

    private readonly IPreferenciasUsuario _preferencias;

    public VentaDialogService(
        IServiceProvider serviceProvider,
        IAvisoFlotanteService avisos,
        IPreferenciasUsuario preferencias)
    {
        _preferencias = preferencias ?? throw new ArgumentNullException(nameof(preferencias));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
    }

    public Task<ResultadoCobro?> MostrarCobroModalAsync(
        decimal totalVenta,
        ClienteDto? cliente,
        OpcionesFacturacionCobro opcionesFacturacion)
    {
        var viewModel = new CobroModalViewModel(
            totalVenta,
            cliente,
            opcionesFacturacion,
            _preferencias.ImprimirTicketPorDefecto);
        var dialog = new CobroModalDialog(viewModel)
        {
            Owner = System.Windows.Application.Current?.MainWindow
        };

        bool? resultado = dialog.ShowDialog();
        if (resultado == true && viewModel.OperacionConfirmada)
        {
            return Task.FromResult<ResultadoCobro?>(new ResultadoCobro(
                viewModel.PagosImputados.ToList(),
                viewModel.ImprimirTicket,
                viewModel.MostrarFacturar && viewModel.Facturar));
        }

        return Task.FromResult<ResultadoCobro?>(null);
    }

    public Task<ClienteDto?> MostrarSeleccionarClienteModalAsync(ClienteDto? clienteActual)
    {
        var clienteService = _serviceProvider.GetRequiredService<IClienteService>();
        var logger = _serviceProvider.GetService<ILogger<SeleccionarClienteModalViewModel>>();

        // Al cerrarse el modal se descarta su ViewModel, que cancela la búsqueda pendiente (H-19).
        using var viewModel = new SeleccionarClienteModalViewModel(clienteService, logger);
        // Si se abre desde otro modal (el editor de presupuestos), el dueño es ese modal: con la ventana principal de dueña
        // quedaría detrás de él.
        var dialog = new SeleccionarClienteModalDialog(viewModel)
        {
            Owner = System.Windows.Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? System.Windows.Application.Current?.MainWindow
        };

        bool? resultado = dialog.ShowDialog();
        if (resultado == true && viewModel.OperacionConfirmada)
        {
            return Task.FromResult(viewModel.ClienteElegido);
        }

        return Task.FromResult(clienteActual);
    }

    public ResultadoDescuento? MostrarDescuento(string titulo, decimal importe, DescuentoDto? actual)
    {
        var viewModel = new DescuentoDialogViewModel(titulo, importe, actual);
        // Puede abrirse desde otro modal (el editor de presupuestos o de listas): el dueño es la ventana activa.
        var dialog = new DescuentoDialog(viewModel)
        {
            Owner = System.Windows.Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                ?? System.Windows.Application.Current?.MainWindow
        };

        dialog.ShowDialog();

        return viewModel.Resultado;
    }

    public bool Confirmar(string titulo, string mensaje)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        var res = owner != null
            ? MessageBox.Show(owner, mensaje, titulo, MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(mensaje, titulo, MessageBoxButton.YesNo, MessageBoxImage.Question);

        return res == MessageBoxResult.Yes;
    }

    public string? ElegirRutaFacturaPdf(string nombreSugerido)
    {
        var dialogo = new SaveFileDialog
        {
            Title = "Guardar factura en PDF",
            FileName = nombreSugerido,
            Filter = "Documento PDF (*.pdf)|*.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            OverwritePrompt = true
        };

        var propietario = System.Windows.Application.Current?.MainWindow is { IsVisible: true } ventana ? ventana : null;

        return dialogo.ShowDialog(propietario) == true ? dialogo.FileName : null;
    }

    public void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null)
    {
        _avisos.Mostrar(mensaje, tipo, duracion);
    }

    public void MostrarInformacion(string titulo, string mensaje)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner != null)
        {
            MessageBox.Show(owner, mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public void MostrarAlerta(string titulo, string mensaje)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner != null)
        {
            MessageBox.Show(owner, mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else
        {
            MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void MostrarError(string titulo, string mensaje)
    {
        var owner = System.Windows.Application.Current?.MainWindow;
        if (owner != null)
        {
            MessageBox.Show(owner, mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
