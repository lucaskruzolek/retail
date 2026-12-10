using Retail.Application.DTOs.Actualizaciones;
using Retail.Domain.Enums;

namespace Retail.App.UnitTests.Snapshots;

/// <summary>
/// Datos de muestra de la tarjeta Actualizaciones de Ajustes (Track 6.8) para las capturas.
/// </summary>
internal static class DatosDeMuestraActualizaciones
{
    public static ActualizacionDisponibleDto VersionNueva()
    {
        return new ActualizacionDisponibleDto(
            "1.3.0",
            "1.4.0",
            new DateTimeOffset(2026, 12, 2, 13, 30, 0, TimeSpan.Zero),
            "Nuevo editor de presupuestos y mejoras en el importador de catálogos.",
            true,
            true);
    }

    /// <summary>Historial con un registro de cada estado; con <paramref name="conPendiente"/> el más nuevo está aprobado.</summary>
    public static IReadOnlyList<RegistroActualizacionDto> Historial(bool conPendiente)
    {
        var lista = new List<RegistroActualizacionDto>();

        if (conPendiente)
        {
            lista.Add(Registro(4, "1.4.0", EstadoActualizacionEnum.Aprobada, new DateTime(2026, 12, 4, 1, 0, 0, DateTimeKind.Utc), null, null, null));
        }

        lista.Add(Registro(
            3,
            "1.3.0",
            EstadoActualizacionEnum.Aplicada,
            new DateTime(2026, 11, 20, 1, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 20, 1, 6, 0, DateTimeKind.Utc),
            "1.2.1",
            "Actualización aplicada en 6 minutos."));
        lista.Add(Registro(
            2,
            "1.2.5",
            EstadoActualizacionEnum.Fallida,
            new DateTime(2026, 11, 5, 1, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 5, 1, 2, 0, DateTimeKind.Utc),
            "1.2.1",
            "No se pudo aplicar la migración de la base de datos; se volvió a la versión anterior y la base se restauró del respaldo previo."));
        lista.Add(Registro(
            1,
            "1.2.1",
            EstadoActualizacionEnum.Cancelada,
            new DateTime(2026, 10, 22, 1, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 10, 21, 18, 0, 0, DateTimeKind.Utc),
            null,
            null));

        return lista;
    }

    private static RegistroActualizacionDto Registro(
        int id,
        string version,
        EstadoActualizacionEnum estado,
        DateTime programadaUtc,
        DateTime? finUtc,
        string? anterior,
        string? detalle)
    {
        return new RegistroActualizacionDto
        {
            IdRegistroActualizacion = id,
            Version = version,
            Estado = estado,
            FechaProgramadaUtc = programadaUtc,
            IdUsuarioAprobo = 1,
            NombreUsuarioAprobo = "lkruzolek",
            FechaAprobacionUtc = programadaUtc.AddHours(-6),
            FechaFinUtc = finUtc,
            VersionAnterior = anterior,
            Detalle = detalle,
        };
    }
}
