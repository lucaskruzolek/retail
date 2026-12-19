using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Reportes;

/// <summary>
/// Lo que dejó un servicio en el período (RF-25, rentabilidad). Un servicio no tiene costo calculable (tinta,
/// electricidad, desgaste de la máquina), así que se informa su ingreso y no su margen.
/// </summary>
public record class IngresoServicioFilaDto : BaseDto
{
    public int IdArticulo { get; init; }

    public string Descripcion { get; init; } = string.Empty;

    public int Unidades { get; init; }

    public decimal IngresoNeto { get; init; }
}
