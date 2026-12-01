using Retail.Domain.Enums;

namespace Retail.Domain.Exceptions;

/// <summary>
/// Excepción lanzada cuando se intenta llevar un comprobante fiscal a un estado que su ciclo de vida no permite
/// (por ejemplo, autorizar uno que nunca reservó número).
/// </summary>
public class TransicionComprobanteFiscalInvalidaException : DomainException
{
    public EstadoComprobanteFiscalEnum EstadoActual { get; }

    public TransicionComprobanteFiscalInvalidaException(EstadoComprobanteFiscalEnum estadoActual, string operacion)
        : base($"No se puede {operacion} un comprobante fiscal en estado {estadoActual}.")
    {
        EstadoActual = estadoActual;
    }
}
