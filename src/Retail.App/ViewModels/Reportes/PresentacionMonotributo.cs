using Retail.App.ViewModels.Comun;
using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Reportes;

/// <summary>
/// Reglas de presentación del monitor del monotributo que comparten la página y el aviso del tablero: qué semáforo le toca
/// a cada nivel y cómo se escriben las fechas y los meses en es-AR.
/// </summary>
public static class PresentacionMonotributo
{
    /// <summary>
    /// Ok es éxito; Atención, advertencia; y los tres niveles que ya implican un cambio de categoría o la salida del régimen
    /// (supera la categoría, riesgo de exclusión y excluido) son peligro. El título del nivel los distingue.
    /// </summary>
    public static SeveridadAvisoEnum Severidad(NivelAlertaMonotributoEnum nivel) => nivel switch
    {
        NivelAlertaMonotributoEnum.Ok => SeveridadAvisoEnum.Exito,
        NivelAlertaMonotributoEnum.Atencion => SeveridadAvisoEnum.Advertencia,
        _ => SeveridadAvisoEnum.Peligro
    };

    /// <summary>"5 de febrero de 2027".</summary>
    public static string FechaLarga(DateOnly fecha) => fecha.ToString("d 'de' MMMM 'de' yyyy", FormatoReporte.Cultura);

    /// <summary>"31/12/2026".</summary>
    public static string FechaCorta(DateOnly fecha) => fecha.ToString("dd/MM/yyyy", FormatoReporte.Cultura);

    /// <summary>"ene 26": el mes abreviado sin punto y el año de dos cifras, para el eje del gráfico.</summary>
    public static string MesCorto(int anio, int mes)
    {
        return new DateOnly(anio, mes, 1).ToString("MMM yy", FormatoReporte.Cultura).Replace(".", string.Empty);
    }

    /// <summary>"mayo de 2026".</summary>
    public static string MesLargo(DateOnly fecha) => fecha.ToString("MMMM 'de' yyyy", FormatoReporte.Cultura);
}
