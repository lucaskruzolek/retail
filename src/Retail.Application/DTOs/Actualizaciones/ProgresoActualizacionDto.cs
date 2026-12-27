using System.Globalization;

namespace Retail.Application.DTOs.Actualizaciones;

/// <summary>
/// En qué paso va una actualización. Viaja como texto (<c>"42 % · Descargando…"</c>): el del servidor, en el aviso de
/// mantenimiento, que ya leen todas las PC; el de cada terminal, en un archivo de su instalación.
/// </summary>
/// <param name="Porcentaje">Avance total, de 0 a 100; <c>null</c> si no se puede medir.</param>
public sealed record ProgresoActualizacionDto(int? Porcentaje, string Detalle)
{
    private const string Separador = " % · ";

    public override string ToString() =>
        Porcentaje is { } porcentaje ? string.Create(CultureInfo.InvariantCulture, $"{porcentaje}{Separador}{Detalle}") : Detalle;

    public static ProgresoActualizacionDto? Interpretar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var corte = texto.IndexOf(Separador, StringComparison.Ordinal);
        return corte > 0 && int.TryParse(texto[..corte], NumberStyles.None, CultureInfo.InvariantCulture, out var porcentaje)
            ? new ProgresoActualizacionDto(Math.Min(porcentaje, 100), texto[(corte + Separador.Length)..])
            : new ProgresoActualizacionDto(null, texto);
    }
}
