using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Un renglón de la factura en PDF. <see cref="PrecioUnitario"/> e <see cref="Importe"/> son los guardados en la venta
/// (IVA incluido). <see cref="PrecioUnitarioSinIva"/> e <see cref="ImporteSinIva"/> son informativos para la Factura A
/// y se calculan antes de prorratear el descuento de la venta: el neto gravado oficial es el del desglose.
/// </summary>
public record class RenglonFacturaDto
{
    public required string Descripcion { get; init; }

    public required int Cantidad { get; init; }

    public required decimal PrecioUnitario { get; init; }

    /// <summary>Bonificación de la línea, con IVA.</summary>
    public decimal Bonificacion { get; init; }

    /// <summary>Bonificación de la línea sin IVA (Factura A).</summary>
    public decimal BonificacionSinIva { get; init; }

    public required TratamientoIvaEnum TratamientoIva { get; init; }

    /// <summary>Alícuota como porcentaje (21, 10,5 o 0 para el exento).</summary>
    public required decimal AlicuotaPorcentaje { get; init; }

    public required decimal Importe { get; init; }

    public required decimal PrecioUnitarioSinIva { get; init; }

    public required decimal ImporteSinIva { get; init; }
}
