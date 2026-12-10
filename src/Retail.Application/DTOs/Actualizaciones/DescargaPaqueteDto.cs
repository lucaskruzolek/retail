namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Lo que realmente se descargó (SHA-256 en hexadecimal y tamaño en bytes), para compararlo con el manifiesto.
/// </summary>
public sealed record DescargaPaqueteDto(string Sha256, long TamanoBytes);
