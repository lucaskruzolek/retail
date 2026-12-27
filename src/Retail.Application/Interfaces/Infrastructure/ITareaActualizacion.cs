namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Puerto hacia la tarea programada de actualización de <b>esta</b> PC (AU-2). La aplicación no puede escribir en Program
/// Files, pero sí pedir que la tarea <c>SYSTEM</c> corra ya, sin esperar su próximo ciclo (AU-21).
/// </summary>
public interface ITareaActualizacion
{
    /// <summary>
    /// Pide que la tarea corra ahora. Devuelve <c>false</c> si no está registrada o no hay permiso para iniciarla: queda el
    /// ciclo periódico como respaldo. Nunca lanza.
    /// </summary>
    bool Solicitar();

    /// <summary>La tarea está corriendo en este momento. Ante cualquier error devuelve <c>false</c>.</summary>
    bool EstaEnEjecucion();

    /// <summary>
    /// Da a los usuarios de la PC permiso para iniciar la tarea (AU-21), nunca para modificarla. Lo llama la propia tarea, que
    /// corre como <c>SYSTEM</c>: repara las PC donde se registró antes de que existiera ese permiso. Nunca lanza.
    /// </summary>
    void PermitirInicioAUsuarios();
}
