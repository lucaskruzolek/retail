using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Descuento de una línea o de una compra entera (RF-38, DC-01): un porcentaje o un importe en pesos. Es la única
/// regla de cálculo del sistema, así que el servidor y la pantalla obtienen siempre el mismo importe. "Sin descuento"
/// se representa con <c>null</c>, nunca con un valor cero (DC-06).
/// </summary>
public sealed record DescuentoComercial
{
    public const decimal PorcentajeMaximo = 100m;

    private DescuentoComercial(TipoDescuentoEnum tipo, decimal valor)
    {
        Tipo = tipo;
        Valor = valor;
    }

    public TipoDescuentoEnum Tipo { get; }

    /// <summary>Porcentaje (0 a 100) o importe en pesos, según <see cref="Tipo"/>.</summary>
    public decimal Valor { get; }

    /// <summary>Crea un descuento validando DC-06.</summary>
    /// <exception cref="DomainException">El tipo o el valor no son válidos.</exception>
    public static DescuentoComercial Crear(TipoDescuentoEnum tipo, decimal valor)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new DomainException("El tipo de descuento no es válido.");
        }

        if (valor <= 0m)
        {
            throw new DomainException("El descuento debe ser mayor que cero.");
        }

        if (tipo == TipoDescuentoEnum.Porcentaje && valor > PorcentajeMaximo)
        {
            throw new DomainException("El descuento porcentual no puede superar el 100 %.");
        }

        if (decimal.Round(valor, 2) != valor)
        {
            throw new DomainException("El descuento admite hasta 2 decimales.");
        }

        return new DescuentoComercial(tipo, valor);
    }

    /// <summary>
    /// Reconstruye el descuento a partir de las columnas guardadas; <c>null</c> si no hay descuento.
    /// </summary>
    public static DescuentoComercial? Desde(TipoDescuentoEnum? tipo, decimal? valor)
    {
        return tipo is { } t && valor is { } v ? Crear(t, v) : null;
    }

    /// <summary>
    /// Importe que se descuenta de <paramref name="importe"/>. Un porcentaje se redondea a pesos enteros, con el punto
    /// medio alejándose del cero; el 100 % descuenta el importe exacto (DC-04). El resultado nunca supera el importe
    /// (DC-05).
    /// </summary>
    public decimal CalcularSobre(decimal importe)
    {
        if (importe <= 0m)
        {
            return 0m;
        }

        var descontado = Tipo switch
        {
            TipoDescuentoEnum.Monto => Valor,
            _ when Valor == PorcentajeMaximo => importe,
            _ => Math.Round(importe * Valor / 100m, 0, MidpointRounding.AwayFromZero)
        };

        return Math.Min(descontado, importe);
    }
}
