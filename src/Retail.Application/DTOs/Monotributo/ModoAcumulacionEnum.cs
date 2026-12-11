namespace Retail.Application.DTOs.Monotributo;

/// <summary>Cómo se acumulan los importes de cada período de la herramienta "Compras y facturación" (MM-27).</summary>
public enum ModoAcumulacionEnum
{
    /// <summary>Cada período muestra solo lo suyo: sirve para ver un mes puntual.</summary>
    PorPeriodo = 0,

    /// <summary>Cada período suma todo lo anterior desde el inicio del filtro: muestra si la relación se compensa.</summary>
    Acumulado = 1,

    /// <summary>
    /// Cada mes suma los últimos N meses, él incluido. Con N = 12 es la misma ventana que mira ARCA. Solo con agrupación
    /// mensual.
    /// </summary>
    VentanaMovil = 2
}
