namespace Retail.Domain.Enums;

/// <summary>
/// Forma en que se expresa un descuento comercial (RF-38, DC-01).
/// </summary>
public enum TipoDescuentoEnum
{
    /// <summary>Porcentaje sobre el importe al que se aplica.</summary>
    Porcentaje = 1,

    /// <summary>Importe fijo en pesos.</summary>
    Monto = 2
}
