using Retail.Application.DTOs.Reportes;

namespace Retail.Application.Services.Reportes;

/// <summary>
/// Hora local del comercio a partir de un <see cref="TimeProvider"/>. Los reportes trabajan con días calendario
/// locales (D-9); inyectar el reloj permite probarlos sin depender de la zona de la máquina.
/// </summary>
internal static class FechasLocales
{
    /// <summary>Fecha y hora actuales en la zona local del reloj.</summary>
    public static DateTime AhoraLocal(this TimeProvider reloj)
    {
        return TimeZoneInfo.ConvertTime(reloj.GetUtcNow(), reloj.LocalTimeZone).DateTime;
    }

    /// <summary>Día calendario actual en la zona local del reloj.</summary>
    public static DateOnly HoyLocal(this TimeProvider reloj)
    {
        return DateOnly.FromDateTime(reloj.AhoraLocal());
    }

    /// <summary>
    /// Rango UTC <c>[desde 00:00, hasta + 1 día 00:00)</c> de un período de días locales (D-9). Supone que la zona no
    /// cambia de horario dentro del rango (R-2): Argentina no aplica horario de verano desde 2009.
    /// </summary>
    public static RangoUtcDto CrearRangoUtc(this TimeProvider reloj, DateOnly desde, DateOnly hasta)
    {
        var zona = reloj.LocalTimeZone;
        var desdeUtc = InicioDeDiaEnUtc(desde, zona);
        var hastaExclusivoUtc = InicioDeDiaEnUtc(hasta.AddDays(1), zona);
        var desfaseMinutos = (int)zona.GetUtcOffset(desdeUtc).TotalMinutes;

        return new RangoUtcDto(desdeUtc, hastaExclusivoUtc, desfaseMinutos);
    }

    private static DateTime InicioDeDiaEnUtc(DateOnly dia, TimeZoneInfo zona)
    {
        var inicioLocal = DateTime.SpecifyKind(dia.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);

        return TimeZoneInfo.ConvertTimeToUtc(inicioLocal, zona);
    }
}
