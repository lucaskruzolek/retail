namespace Retail.App.Services;

/// <summary>
/// Diálogos de la sección Actualizaciones de Ajustes: las confirmaciones y los errores son modales (el Gerente debe leerlos
/// antes de seguir) y el éxito es un aviso flotante.
/// </summary>
public interface IActualizacionDialogService
{
    bool Confirmar(string titulo, string mensaje);

    void MostrarError(string titulo, string mensaje);

    /// <summary>Cierra Retail en esta PC ahora mismo y deja abierta la ventana con el avance de la actualización.</summary>
    void CerrarParaActualizar();

    void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null);
}
