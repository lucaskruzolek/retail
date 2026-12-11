namespace Retail.Domain.Enums;

/// <summary>
/// Ciclo de vida de una actualización del producto: nace <c>Aprobada</c> y termina en uno de los otros tres estados.
/// </summary>
public enum EstadoActualizacionEnum
{
    Aprobada = 1,
    Aplicada = 2,
    Fallida = 3,
    Cancelada = 4
}
