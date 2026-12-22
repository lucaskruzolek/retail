using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Ventas;

/// <summary>
/// Línea de ítem vendido dentro de una operación en mostrador.
/// </summary>
public record class DetalleVentaDto
{
    private readonly decimal? _montoDescuento;

    public required int IdArticulo { get; init; }
    public string? CodigoBarras { get; init; }
    public required string Descripcion { get; init; }
    public required int Cantidad { get; init; }
    public required decimal PrecioUnitario { get; init; }
    /// <summary>Descuento de la línea completa, o <c>null</c> (DC-02).</summary>
    public DescuentoDto? Descuento { get; init; }

    /// <summary>
    /// Importe descontado de la línea. En los DTO de salida es el guardado (DC-09); en los de entrada, el que calcula
    /// la misma regla del dominio.
    /// </summary>
    public decimal MontoDescuento
    {
        get => _montoDescuento ?? Descuento?.CalcularSobre(Cantidad * PrecioUnitario) ?? 0m;
        init => _montoDescuento = value;
    }

    /// <summary>Importe neto de la línea (DC-11).</summary>
    public decimal SubtotalItem => Cantidad * PrecioUnitario - MontoDescuento;
}
