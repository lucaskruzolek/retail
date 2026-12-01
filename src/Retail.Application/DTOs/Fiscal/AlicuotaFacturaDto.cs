namespace Retail.Application.DTOs.Fiscal;

/// <summary>Una fila del IVA discriminado de la Factura A: base imponible e IVA de una alícuota gravada.</summary>
public record class AlicuotaFacturaDto
{
    public required decimal AlicuotaPorcentaje { get; init; }

    public required decimal ImporteNetoGravado { get; init; }

    public required decimal ImporteIva { get; init; }
}
