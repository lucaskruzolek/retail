namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Desenlace de una ejecución del agente. <c>Postergada</c> no es un error: la tarea volverá a intentarlo.
/// </summary>
public enum ResultadoActualizacion
{
    NoConfigurada,
    SinNovedades,
    Postergada,
    Aplicada,
    Fallida
}
