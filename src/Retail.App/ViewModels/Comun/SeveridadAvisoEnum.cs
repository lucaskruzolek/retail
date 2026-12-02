namespace Retail.App.ViewModels.Comun;

/// <summary>
/// Gravedad de una franja de aviso en la página (no flotante): elige el semáforo del sistema de diseño. El color nunca es
/// la única señal: cada franja lleva ícono y texto.
/// </summary>
public enum SeveridadAvisoEnum
{
    /// <summary>Dato sin urgencia: superficie neutra.</summary>
    Informacion = 0,

    /// <summary>Todo en orden: semáforo de éxito.</summary>
    Exito = 1,

    /// <summary>Requiere atención pero no es grave: semáforo de advertencia.</summary>
    Advertencia = 2,

    /// <summary>Riesgo concreto: semáforo de peligro.</summary>
    Peligro = 3
}
