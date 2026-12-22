using System.Globalization;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Application.DTOs.Common;

/// <summary>
/// Descuento de una línea o de una compra (RF-38). El cliente envía tipo y valor; el importe lo calcula el dominio
/// (DC-09), con la misma regla en la pantalla y en el servidor.
/// </summary>
/// <param name="Tipo">Porcentaje o importe.</param>
/// <param name="Valor">Porcentaje (hasta 100) o importe en pesos; mayor que cero.</param>
public sealed record DescuentoDto(TipoDescuentoEnum Tipo, decimal Valor)
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Texto corto para pantallas y documentos: <c>10 %</c> o <c>$ 200</c>.</summary>
    public string Etiqueta => Tipo == TipoDescuentoEnum.Porcentaje
        ? $"{Valor.ToString("0.##", Cultura)} %"
        : Valor.ToString(Valor == decimal.Truncate(Valor) ? "C0" : "C2", Cultura);

    /// <exception cref="Domain.Exceptions.DomainException">El tipo o el valor no son válidos.</exception>
    public DescuentoComercial ADominio()
    {
        return DescuentoComercial.Crear(Tipo, Valor);
    }

    public decimal CalcularSobre(decimal importe)
    {
        return ADominio().CalcularSobre(importe);
    }

    public static DescuentoDto? Desde(DescuentoComercial? descuento)
    {
        return descuento is null ? null : new DescuentoDto(descuento.Tipo, descuento.Valor);
    }

    public static DescuentoDto? Desde(TipoDescuentoEnum? tipo, decimal? valor)
    {
        return tipo is { } t && valor is { } v ? new DescuentoDto(t, v) : null;
    }
}
