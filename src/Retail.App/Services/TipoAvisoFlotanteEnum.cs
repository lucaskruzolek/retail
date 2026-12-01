namespace Retail.App.Services;

/// <summary>
/// Naturaleza de un aviso flotante: define el color, el ícono y cuánto tiempo permanece en pantalla.
/// Los errores no figuran acá a propósito: interrumpen con un diálogo modal para que se lean (ver <see cref="IAvisoFlotanteService"/>).
/// </summary>
public enum TipoAvisoFlotanteEnum
{
    /// <summary>La operación terminó bien ("Turno abierto", "Factura guardada").</summary>
    Exito,

    /// <summary>Dato para el operador que no requiere acción.</summary>
    Informacion,

    /// <summary>Algo a tener en cuenta o una guía ("Seleccione un artículo"); dura más tiempo en pantalla.</summary>
    Advertencia
}
