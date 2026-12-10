using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Fila del historial de actualizaciones para Ajustes.
/// </summary>
public sealed record RegistroActualizacionDto
{
    public required int IdRegistroActualizacion { get; init; }

    public required string Version { get; init; }

    public required EstadoActualizacionEnum Estado { get; init; }

    public required DateTime FechaProgramadaUtc { get; init; }

    public int? IdUsuarioAprobo { get; init; }

    public required string NombreUsuarioAprobo { get; init; }

    public required DateTime FechaAprobacionUtc { get; init; }

    public DateTime? FechaFinUtc { get; init; }

    public string? VersionAnterior { get; init; }

    public string? Detalle { get; init; }
}
