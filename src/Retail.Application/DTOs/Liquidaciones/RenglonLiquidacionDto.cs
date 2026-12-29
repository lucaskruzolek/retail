using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>
/// Renglón de la factura única. Junta las entregas del mismo artículo con igual precio e IVA y sin bonificación.
/// </summary>
public record class RenglonLiquidacionDto
{
    public required string Descripcion { get; init; }

    public required int Cantidad { get; init; }

    public required decimal Precio { get; init; }

    public required decimal Bonificacion { get; init; }

    public required decimal Importe { get; init; }

    public required TratamientoIvaEnum TratamientoIva { get; init; }
}
