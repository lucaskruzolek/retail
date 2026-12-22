using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Listas;

/// <summary>
/// Renglón de una lista con el precio del catálogo de hoy (L-08). Si el artículo fue dado de baja
/// (<see cref="EstaDisponible"/> en <c>false</c>) el precio y el subtotal son solo informativos y no suman al total
/// de la lista (L-13).
/// </summary>
public record class RenglonListaDto
{
    public required int IdArticulo { get; init; }

    public string? CodigoBarras { get; init; }

    public required string Descripcion { get; init; }

    public required int Cantidad { get; init; }

    public required decimal PrecioActual { get; init; }

    /// <summary>Descuento de la línea, o <c>null</c> (DC-10).</summary>
    public DescuentoDto? Descuento { get; init; }

    /// <summary>Importe descontado al precio de hoy; <see cref="Subtotal"/> es el neto.</summary>
    public decimal MontoDescuento { get; init; }

    public required decimal Subtotal { get; init; }

    public required bool EstaDisponible { get; init; }
}
