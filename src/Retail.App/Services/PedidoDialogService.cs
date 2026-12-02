using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Retail.App.Helpers;
using Retail.App.ViewModels.Pedidos;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Pedidos;

namespace Retail.App.Services;

/// <summary>
/// Implementación WPF de los diálogos del módulo de pedidos a proveedor (Track 4.3).
/// </summary>
public class PedidoDialogService : IPedidoDialogService
{
    private readonly ILogger<PedidoDialogService> _logger;
    private readonly IAvisoFlotanteService _avisos;

    public PedidoDialogService(ILogger<PedidoDialogService> logger, IAvisoFlotanteService avisos)
    {
        _avisos = avisos ?? throw new ArgumentNullException(nameof(avisos));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool Confirmar(string titulo, string mensaje)
    {
        return MessageBox.Show(mensaje, titulo, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    public void MostrarAlerta(string titulo, string mensaje)
    {
        MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public void MostrarError(string titulo, string mensaje)
    {
        _logger.LogError("Diálogo de error en pedidos. Título: {Titulo}, Mensaje: {Mensaje}", titulo, mensaje);
        MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    public RespuestaPedirArticulos MostrarPedirArticulos(
        VistaPreviaPedidoDto vistaPrevia,
        IReadOnlyList<string> avisosPrevios,
        bool ofrecerIncorporar)
    {
        ArgumentNullException.ThrowIfNull(vistaPrevia);
        ArgumentNullException.ThrowIfNull(avisosPrevios);

        var viewModel = new PedirArticulosViewModel(vistaPrevia, avisosPrevios, ofrecerIncorporar);
        var dialog = new PedirArticulosDialog(viewModel)
        {
            Owner = System.Windows.Application.Current.MainWindow
        };

        return dialog.ShowDialog() == true ? viewModel.ObtenerRespuesta() : RespuestaPedirArticulos.Cancelada;
    }

    public void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null)
    {
        _avisos.Mostrar(mensaje, tipo, duracion);
    }

    public bool CopiarTexto(string texto)
    {
        return PortapapelesSeguro.TryCopiar(texto);
    }

    public bool CopiarImagen(byte[] png)
    {
        return PortapapelesSeguro.TryCopiarImagen(png);
    }

    public string? ElegirRutaImagen(string nombreSugerido)
    {
        var dialogo = new SaveFileDialog
        {
            Title = "Guardar pedido como imagen",
            FileName = nombreSugerido,
            Filter = "Imagen PNG (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            OverwritePrompt = true
        };

        var propietario = System.Windows.Application.Current?.MainWindow is { IsVisible: true } ventana ? ventana : null;

        return dialogo.ShowDialog(propietario) == true ? dialogo.FileName : null;
    }

    public bool AbrirEnlace(Uri enlace)
    {
        ArgumentNullException.ThrowIfNull(enlace);

        try
        {
            Process.Start(new ProcessStartInfo(enlace.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            _logger.LogWarning(ex, "No se pudo abrir el enlace de envío del pedido");
            return false;
        }
    }
}
