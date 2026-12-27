using System.Windows;

namespace Retail.App.Services;

/// <summary>
/// Implementación con <see cref="MessageBox"/> para las confirmaciones y errores, y con el servicio de avisos flotantes
/// para el éxito.
/// </summary>
public class ActualizacionDialogService : IActualizacionDialogService
{
    private readonly IAvisoFlotanteService _avisos;
    private readonly PresentadorCierre? _presentador;

    public ActualizacionDialogService(IAvisoFlotanteService? avisos = null, PresentadorCierre? presentador = null)
    {
        _presentador = presentador;
        _avisos = avisos ?? new AvisoFlotanteService();
    }

    public bool Confirmar(string titulo, string mensaje)
    {
        var result = MessageBox.Show(mensaje, titulo, MessageBoxButton.YesNo, MessageBoxImage.Question);

        return result == MessageBoxResult.Yes;
    }

    public void MostrarError(string titulo, string mensaje)
    {
        MessageBox.Show(mensaje, titulo, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    public void CerrarParaActualizar()
    {
        _ = _presentador?.CerrarYEsperarActualizacionAsync();
    }

    public void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null)
    {
        _avisos.Mostrar(mensaje, tipo, duracion);
    }
}
