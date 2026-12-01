using System.Collections.ObjectModel;

namespace Retail.App.Services;

/// <summary>
/// Avisos no bloqueantes que flotan sobre la página y se ocultan solos. Reemplazan al <c>MessageBox</c> para lo que solo
/// informa ("salió bien", "seleccione un artículo"): no interrumpen al cajero ni ocupan lugar en la maquetación.
/// <para>
/// Los errores y las reglas de negocio rechazadas siguen siendo diálogos modales (<c>MostrarError</c>, <c>MostrarAlerta</c>):
/// el operador debe leerlos antes de seguir.
/// </para>
/// </summary>
public interface IAvisoFlotanteService
{
    /// <summary>
    /// Avisos visibles ahora, del más viejo al más nuevo. Cambia solo en el hilo de la UI, así que la vista (el anfitrión
    /// del shell) puede enlazarse a ella directamente.
    /// </summary>
    ReadOnlyObservableCollection<AvisoFlotante> Activos { get; }

    /// <summary>
    /// Muestra un aviso. Se puede llamar desde cualquier hilo.
    /// </summary>
    /// <param name="texto">Mensaje, en una o dos líneas. No puede estar vacío.</param>
    /// <param name="tipo">Naturaleza del aviso.</param>
    /// <param name="duracion">Tiempo en pantalla; <c>null</c> usa el predeterminado del tipo.</param>
    void Mostrar(string texto, TipoAvisoFlotanteEnum tipo = TipoAvisoFlotanteEnum.Informacion, TimeSpan? duracion = null);

    /// <summary>Oculta el aviso antes de que venza su tiempo (la ✕). No hace nada si ya no está visible.</summary>
    void Cerrar(AvisoFlotante aviso);
}
