namespace Retail.Infrastructure.Persistence.Configurations;

/// <summary>
/// Regla compartida de las columnas de descuento (DC-06): tipo y valor son ambos nulos o ambos presentes, el valor es
/// mayor que cero y un porcentaje no supera 100. Es la defensa en profundidad de <c>DescuentoComercial</c>.
/// </summary>
internal static class CheckDescuento
{
    public const string Sql =
        "([tipo_descuento] IS NULL AND [valor_descuento] IS NULL) OR " +
        "([tipo_descuento] IS NOT NULL AND [valor_descuento] IS NOT NULL AND [valor_descuento] > 0 AND " +
        "([tipo_descuento] = 'Monto' OR ([tipo_descuento] = 'Porcentaje' AND [valor_descuento] <= 100)))";
}
