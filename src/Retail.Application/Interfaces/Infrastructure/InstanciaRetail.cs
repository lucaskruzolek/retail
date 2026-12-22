namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Contrato entre la aplicación y el agente de actualización sobre qué significa "Retail está abierto en esta PC".
/// </summary>
/// <remarks>
/// Es el mutex de instancia única y no el nombre del proceso: mientras espera la versión nueva, <c>Retail.App.exe</c> sigue
/// vivo mostrando el progreso, pero ya cerró la sesión y soltó el mutex, así que no impide actualizar.
/// </remarks>
public static class InstanciaRetail
{
    public const string NombreMutex = @"Global\Retail.App";
}
