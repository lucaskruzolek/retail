using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Cómo va una actualización, visto desde esta PC.
/// </summary>
/// <param name="ServidorPendiente">El servidor todavía no terminó: hay un aviso de actualización vigente.</param>
/// <param name="AplicandoseEnElServidor">El servidor ya la está aplicando: nadie debe entrar hasta que termine.</param>
/// <param name="VersionInstaladaCambio">En esta PC ya quedó activa una versión distinta de la que está corriendo.</param>
/// <param name="Progreso">Paso en curso, del servidor o de esta PC; <c>null</c> si quien debe hacerlo todavía no empezó.</param>
/// <param name="UltimoEstado">Estado de la última actualización aprobada.</param>
/// <param name="UltimoDetalle">Por qué falló la última actualización, si falló.</param>
public sealed record AvanceActualizacionDto(
    bool ServidorPendiente,
    bool AplicandoseEnElServidor,
    bool VersionInstaladaCambio,
    ProgresoActualizacionDto? Progreso = null,
    EstadoActualizacionEnum? UltimoEstado = null,
    string? UltimoDetalle = null);
