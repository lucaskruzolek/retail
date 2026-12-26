namespace Retail.Application.Exceptions;

/// <summary>
/// No se pudo operar con la copia en la nube: sin Internet, servicio caído o token vencido. No impide usar Retail.
/// </summary>
public class NubeNoDisponibleException : Exception
{
    /// <summary>
    /// La nube respondió, pero no aceptó este pedido en particular (por ejemplo, a su copia le falta una columna): otros
    /// pedidos pueden funcionar.
    /// </summary>
    public bool PedidoRechazado { get; init; }

    public NubeNoDisponibleException()
        : base("No se pudo conectar con la nube.")
    {
    }

    public NubeNoDisponibleException(string message)
        : base(message)
    {
    }

    public NubeNoDisponibleException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
