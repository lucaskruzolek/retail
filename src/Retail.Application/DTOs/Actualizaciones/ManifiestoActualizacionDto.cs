namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Contenido del manifiesto de un canal (<c>canales/piloto/manifiesto.json</c>), en camelCase. Los valores por defecto
/// permiten deserializar un JSON incompleto y que sea el validador quien explique qué falta.
/// </summary>
public sealed record ManifiestoActualizacionDto
{
    public string Version { get; init; } = string.Empty;

    public DateTimeOffset Publicado { get; init; }

    /// <summary>
    /// Ruta del ZIP relativa a la raíz del bucket.
    /// </summary>
    public string Paquete { get; init; } = string.Empty;

    /// <summary>
    /// SHA-256 del ZIP en hexadecimal minúsculas.
    /// </summary>
    public string Sha256 { get; init; } = string.Empty;

    public long TamanoBytes { get; init; }

    /// <summary>
    /// Última migración compilada en esa versión: con ella una terminal sabe si el servidor ya migró la base.
    /// </summary>
    public string? UltimaMigracion { get; init; }

    public string? Notas { get; init; }
}
