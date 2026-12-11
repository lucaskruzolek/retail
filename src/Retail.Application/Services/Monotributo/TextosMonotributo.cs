using Retail.Application.DTOs.Monotributo;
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

    /// <summary>
    /// Aclaración permanente: la categoría se estima solo con los ingresos (MM-26). La superficie, la energía y los
    /// alquileres no se monitorean, pero la ley los sigue usando para categorizar.
    /// </summary>
    public const string LeyendaSoloIngresos =
        "La categoría se estima solo con los ingresos. La superficie, la energía y los alquileres también pueden exigir una categoría mayor.";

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

    /// <summary>Nombre del estado de la relación entre compras y facturado (MM-27).</summary>
    public static string TituloRelacion(EstadoRelacionComprasEnum estado) => estado switch
    {
        EstadoRelacionComprasEnum.SinMovimiento => "Sin movimiento",
        EstadoRelacionComprasEnum.Ok => "En orden",
        EstadoRelacionComprasEnum.SuperaUmbral => "Supera el umbral",
        EstadoRelacionComprasEnum.SinFacturacion => "Compras sin facturación",
        _ => estado.ToString()
    };

    /// <summary>Nombre del modo de acumulación de "Compras y facturación" (MM-27).</summary>
    public static string NombreModo(ModoAcumulacionEnum modo) => modo switch
    {
        ModoAcumulacionEnum.Acumulado => "Acumulado",
        ModoAcumulacionEnum.VentanaMovil => "Ventana móvil",
        _ => "Por período"
    };
}
