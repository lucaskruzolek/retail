using Retail.Application.Services;
using Retail.Domain.Entities;

namespace Retail.Application.DTOs.Sesiones;

/// <summary>
/// Estado del aviso de mantenimiento programado (la fila única de <c>MANTENIMIENTO_PROGRAMADO</c>).
/// </summary>
public record class EstadoMantenimientoDto
{
    /// <summary>Momento (UTC) previsto, o nulo si no hay mantenimiento programado.</summary>
    public DateTime? ProgramadoParaUtc { get; init; }

    public string? Motivo { get; init; }

    /// <summary>Hora (UTC) del servidor de base de datos.</summary>
    public required DateTime AhoraServidorUtc { get; init; }

    public bool HayMantenimiento => ProgramadoParaUtc is not null;

    /// <summary>
    /// Hay una actualización programada o aplicándose y su aviso no es viejo (<see cref="ParametrosActualizacion.VigenciaDelAviso"/>).
    /// </summary>
    public bool ActualizacionPendiente =>
        RegistroActualizacion.EsMotivoDeActualizacion(Motivo)
        && ProgramadoParaUtc is { } programado
        && AhoraServidorUtc - programado < ParametrosActualizacion.VigenciaDelAviso;

    /// <summary>El servidor está aplicando la versión nueva en este momento: no se admiten ingresos.</summary>
    public bool ActualizacionEnCurso => ActualizacionPendiente && RegistroActualizacion.EsMotivoEnCurso(Motivo);
}
