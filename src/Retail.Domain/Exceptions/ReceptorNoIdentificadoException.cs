using System.Globalization;

namespace Retail.Domain.Exceptions;

/// <summary>
/// Excepción lanzada cuando el importe de una venta alcanza el tope de identificación obligatoria del consumidor
/// final y la venta no tiene un cliente asociado (Módulo 5.2, FE-20).
/// </summary>
public class ReceptorNoIdentificadoException : DomainException
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    public decimal Total { get; }

    public decimal Tope { get; }

    public ReceptorNoIdentificadoException(decimal total, decimal tope)
        : base(string.Create(
            Cultura,
            $"El importe {total:N2} alcanza el tope de {tope:N2} a partir del cual es obligatorio identificar al comprador. Asociá a la venta un cliente con DNI, CUIL o CUIT."))
    {
        Total = total;
        Tope = tope;
    }
}
