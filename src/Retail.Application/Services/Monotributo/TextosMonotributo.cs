using Retail.Domain.Enums;

namespace Retail.Application.Services.Monotributo;

/// <summary>
/// Textos en lenguaje simple del monitor del monotributo (Módulo 5.7), compartidos por la pantalla y por el PDF para que
/// los dos digan lo mismo (MM-24).
/// </summary>
public static class TextosMonotributo
{
    /// <summary>Leyenda permanente: el monitor estima, no certifica (MM-24).</summary>
    public const string LeyendaEstimacion = "Estimación basada en los datos de Retail. Verificá los valores de la escala en ARCA.";

    public static string TituloNivel(NivelAlertaMonotributoEnum nivel) => nivel switch
    {
        NivelAlertaMonotributoEnum.Ok => "En orden",
        NivelAlertaMonotributoEnum.Atencion => "Atención",
        NivelAlertaMonotributoEnum.SuperaCategoria => "Supera tu categoría",
        NivelAlertaMonotributoEnum.RiesgoExclusion => "Riesgo de exclusión",
        NivelAlertaMonotributoEnum.Excluido => "Excluido del régimen",
        _ => nivel.ToString()
    };

    public static string ExplicacionNivel(NivelAlertaMonotributoEnum nivel) => nivel switch
    {
        NivelAlertaMonotributoEnum.Ok =>
            "Tus ingresos de los últimos 12 meses están por debajo del 80 % del tope de tu categoría.",
        NivelAlertaMonotributoEnum.Atencion =>
            "Tus ingresos ya pasaron el 80 % del tope de tu categoría. Conviene seguirlos de cerca.",
        NivelAlertaMonotributoEnum.SuperaCategoria =>
            "Tus ingresos superan el tope de tu categoría: en la próxima recategorización vas a tener que subir.",
        NivelAlertaMonotributoEnum.RiesgoExclusion =>
            "Tus ingresos superan el 90 % del tope de la categoría más alta: estás cerca de quedar fuera del monotributo.",
        NivelAlertaMonotributoEnum.Excluido =>
            "Tus ingresos superan el tope de la categoría más alta: corresponde pasar al régimen general.",
        _ => string.Empty
    };

    public static string NombreParametro(ParametroMonotributoEnum parametro) => parametro switch
    {
        ParametroMonotributoEnum.Ingresos => "Ingresos brutos (12 meses)",
        ParametroMonotributoEnum.Superficie => "Superficie afectada",
        ParametroMonotributoEnum.Energia => "Energía eléctrica consumida",
        ParametroMonotributoEnum.Alquileres => "Alquileres devengados",
        _ => parametro.ToString()
    };

    public static string UnidadParametro(ParametroMonotributoEnum parametro) => parametro switch
    {
        ParametroMonotributoEnum.Superficie => "m²",
        ParametroMonotributoEnum.Energia => "kWh",
        _ => "$"
    };
}
