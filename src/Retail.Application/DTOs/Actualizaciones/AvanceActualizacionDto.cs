namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// Cómo va una actualización, visto desde esta PC.
/// </summary>
/// <param name="ServidorPendiente">El servidor todavía no terminó: hay un aviso de actualización vigente.</param>
/// <param name="AplicandoseEnElServidor">El servidor ya empezó a migrar: nadie debe entrar hasta que termine.</param>
/// <param name="VersionInstaladaCambio">En esta PC ya quedó activa una versión distinta de la que está corriendo.</param>
/// <param name="UltimaFallida">La última actualización aprobada falló y se volvió atrás.</param>
public sealed record AvanceActualizacionDto(
    bool ServidorPendiente,
    bool AplicandoseEnElServidor,
    bool VersionInstaladaCambio,
    bool UltimaFallida = false);
