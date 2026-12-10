namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Resultado de <c>EjecutarAsync</c> / <c>RevertirAsync</c>. El agente no lanza por fallas esperables (Application no
/// tiene log): informa en <paramref name="Mensaje"/> y <c>Retail.Cli</c> lo escribe.
/// </summary>
/// <param name="Version">Versión instalada o a la que se volvió, cuando corresponde.</param>
public sealed record ResultadoActualizacionDto(ResultadoActualizacion Resultado, string Mensaje, string? Version = null);
