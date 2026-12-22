using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Presupuestos;

/// <summary>
/// Renglón de artículo cotizado con su precio unitario pactado congelado por 15 días.
/// </summary>
public record class DetallePresupuestoDto
{
    private readonly decimal? _montoDescuento;

    public required int IdArticulo { get; init; }
    public string? CodigoBarras { get; init; }
    public required string Descripcion { get; init; }
    public required int Cantidad { get; init; }
    public required decimal PrecioUnitarioPactado { get; init; }
    /// <summary>Descuento de la línea completa, o <c>null</c> (DC-02).</summary>
    public DescuentoDto? Descuento { get; init; }

    /// <summary>
    /// Importe descontado de la línea. En los DTO de salida es el guardado (DC-09); en los de entrada, el que calcula
    /// la misma regla del dominio.
    /// </summary>
    public decimal MontoDescuento
    {
        get => _montoDescuento ?? Descuento?.CalcularSobre(Cantidad * PrecioUnitarioPactado) ?? 0m;
        init => _montoDescuento = value;
    }

    /// <summary>Importe de la línea antes de su descuento.</summary>
    public decimal ImporteBruto => Cantidad * PrecioUnitarioPactado;

    /// <summary>Importe neto de la línea (DC-11).</summary>
    public decimal SubtotalItem => Cantidad * PrecioUnitarioPactado - MontoDescuento;
}
