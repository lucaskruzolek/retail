using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.ViewModels.Clientes;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.Interfaces.Services;

namespace Retail.App.Services;

/// <summary>
/// Implementación de los servicios de diálogo modal para el módulo de clientes y cuentas corrientes.
/// </summary>
public class ClienteDialogService : IClienteDialogService
{
    private readonly ILogger<ClienteDialogService> _logger;
    private readonly IAvisoFlotanteService _avisos;
    private readonly IServiceProvider? _serviceProvider;

    public ClienteDialogService(
        IServiceProvider? serviceProvider = null,
        ILogger<ClienteDialogService>? logger = null,
        IAvisoFlotanteService? avisos = null)
    {
        _serviceProvider = serviceProvider;
        _logger = logger ?? NullLogger<ClienteDialogService>.Instance;
        _avisos = avisos ?? new AvisoFlotanteService();
    }

    public bool Confirmar(string titulo, string mensaje)
    {
        var result = MessageBox.Show(
            mensaje,
            titulo,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        return result == MessageBoxResult.Yes;
    }

    public void MostrarError(string titulo, string mensaje)
    {
        _logger.LogError("Diálogo de error en clientes. Título: {Titulo}, Mensaje: {Mensaje}", titulo, mensaje);

        MessageBox.Show(
            mensaje,
            titulo,
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    public void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null)
    {
        _avisos.Mostrar(mensaje, tipo, duracion);
    }

    public void MostrarInformacion(string titulo, string mensaje)
    {
        MessageBox.Show(
            mensaje,
            titulo,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    public CrearClienteDto? MostrarDialogoCrear(Func<CrearClienteDto, Task>? onGuardarAsync = null)
    {
        using var scope = _serviceProvider?.CreateScope();
        var vm = new ClienteFormViewModel(scope?.ServiceProvider.GetService<IPadronService>());
        vm.ConfigurarAlta();

        if (onGuardarAsync != null)
        {
            vm.OnGuardarAsync = async () =>
            {
                await onGuardarAsync(vm.GenerarCrearDto());
            };
        }

        var dialog = new ClienteFormDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        // Sin await: el método devuelve el control a la ventana enseguida y no lanza (captura todo). Si el diálogo se
        // cierra antes, la excepción por scope liberado también queda capturada.
        _ = vm.InicializarConsultaArcaAsync();

        var result = dialog.ShowDialog();
        return result == true ? vm.GenerarCrearDto() : null;
    }

    public ActualizarClienteDto? MostrarDialogoModificar(ClienteDto cliente, Func<ActualizarClienteDto, Task>? onGuardarAsync = null)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        using var scope = _serviceProvider?.CreateScope();
        var vm = new ClienteFormViewModel(scope?.ServiceProvider.GetService<IPadronService>());
        vm.ConfigurarEdicion(cliente);

        if (onGuardarAsync != null)
        {
            vm.OnGuardarAsync = async () =>
            {
                await onGuardarAsync(vm.GenerarActualizarDto());
            };
        }

        var dialog = new ClienteFormDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        // Sin await: el método devuelve el control a la ventana enseguida y no lanza (captura todo). Si el diálogo se
        // cierra antes, la excepción por scope liberado también queda capturada.
        _ = vm.InicializarConsultaArcaAsync();

        var result = dialog.ShowDialog();
        return result == true ? vm.GenerarActualizarDto() : null;
    }

    public Task<CobranzaResultadoDto?> MostrarCobranzaModalAsync(ClienteDto cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        if (_serviceProvider == null)
        {
            throw new InvalidOperationException("No se ha configurado el proveedor de servicios en ClienteDialogService.");
        }

        var clienteService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IClienteService>(_serviceProvider);
        var cajaService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<ICajaService>(_serviceProvider);

        var sesion = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<ICurrentUserSession>(_serviceProvider);

        var vm = new CobranzaModalViewModel(clienteService, cajaService, sesion, cliente);
        var dialog = new CobranzaModalDialog(vm);

        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        var result = dialog.ShowDialog();
        return Task.FromResult(result == true ? vm.Resultado : null);
    }

    public LiquidacionDto? MostrarLiquidarCuenta(ClienteDto cliente)
    {
        ArgumentNullException.ThrowIfNull(cliente);

        if (_serviceProvider == null)
        {
            throw new InvalidOperationException("No se ha configurado el proveedor de servicios en ClienteDialogService.");
        }

        // Scope propio: el diálogo no comparte el DbContext con la página de Clientes, que sigue viva detrás.
        using var scope = _serviceProvider.CreateScope();
        var vm = ActivatorUtilities.CreateInstance<LiquidarCuentaViewModel>(scope.ServiceProvider, cliente);
        var dialog = new LiquidarCuentaDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true ? vm.Resultado : null;
    }
}
