namespace Retail.Domain.Enums;

/// <summary>
/// Los cuatro parámetros con los que el régimen simplificado determina la categoría (Módulo 5.7, MM-07). La categoría
/// que corresponde es la más alta que exija cualquiera de ellos. El orden de los miembros desempata cuál se informa como
/// limitante.
/// </summary>
public enum ParametroMonotributoEnum
{
    /// <summary>Ingresos brutos de los últimos 12 meses.</summary>
    Ingresos = 0,

    /// <summary>Superficie afectada a la actividad, en metros cuadrados.</summary>
    Superficie = 1,

    /// <summary>Energía eléctrica consumida en el año, en kWh.</summary>
    Energia = 2,

    /// <summary>Alquileres devengados en el año.</summary>
    Alquileres = 3
}
