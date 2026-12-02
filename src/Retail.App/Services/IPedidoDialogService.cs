using Retail.App.ViewModels.Pedidos;
using Retail.Application.DTOs.Pedidos;

namespace Retail.App.Services;

/// <summary>
/// Diálogos del módulo de pedidos a proveedor (Track 4.3). Desacopla los ViewModels de las ventanas WPF para que
/// sus flujos se prueben sin interfaz.
/// </summary>
public interface IPedidoDialogService
{
    bool Confirmar(string titulo, string mensaje);

    void MostrarAlerta(string titulo, string mensaje);

    void MostrarError(string titulo, string mensaje);

    /// <summary>
    /// Abre el modal de pedido con la vista previa del lote (A-17). Devuelve la acción elegida: cancelar, confirmar
    /// (con los renglones y su cantidad) o incorporar primero, que solo se ofrece si <paramref name="ofrecerIncorporar"/>.
    /// </summary>
    /// <param name="avisosPrevios">Lo que la pantalla de origen ya excluyó, con su motivo.</param>
    RespuestaPedirArticulos MostrarPedirArticulos(
        VistaPreviaPedidoDto vistaPrevia,
        IReadOnlyList<string> avisosPrevios,
        bool ofrecerIncorporar);

    /// <summary>
    /// Aviso flotante que se oculta solo (<see cref="IAvisoFlotanteService"/>): confirma una operación o da una guía sin
    /// interrumpir. Los errores y las reglas rechazadas siguen usando los diálogos modales.
    /// </summary>
    void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null);

    /// <summary>Copia texto al portapapeles. Devuelve <c>false</c> si otra aplicación lo mantuvo bloqueado.</summary>
    bool CopiarTexto(string texto);

    /// <summary>Copia una imagen PNG al portapapeles. Devuelve <c>false</c> si otra aplicación lo mantuvo bloqueado.</summary>
    bool CopiarImagen(byte[] png);

    /// <summary>Pide dónde guardar la imagen del pedido. Devuelve la ruta elegida, o <c>null</c> si se cancela.</summary>
    string? ElegirRutaImagen(string nombreSugerido);

    /// <summary>Abre un enlace con el programa predeterminado del sistema (WhatsApp, navegador). Devuelve <c>false</c> si no se pudo abrir.</summary>
    bool AbrirEnlace(Uri enlace);
}
