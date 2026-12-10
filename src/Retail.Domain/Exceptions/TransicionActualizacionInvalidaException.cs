using Retail.Domain.Enums;

namespace Retail.Domain.Exceptions;

/// <summary>
/// Excepción lanzada cuando se intenta llevar un registro de actualización a un estado que su ciclo de vida no permite
/// (por ejemplo, cancelar una actualización que ya se aplicó).
/// </summary>
public class TransicionActualizacionInvalidaException : DomainException
{
    public EstadoActualizacionEnum EstadoActual { get; }

    public TransicionActualizacionInvalidaException(EstadoActualizacionEnum estadoActual, string operacion)
        : base($"No se puede {operacion} una actualización en estado {estadoActual}.")
    {
        EstadoActual = estadoActual;
    }
}
