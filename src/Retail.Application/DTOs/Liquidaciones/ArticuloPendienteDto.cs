namespace Retail.Application.DTOs.Liquidaciones;

/// <summary>Artículo de una venta pendiente, con su precio original y el de hoy.</summary>
public record class ArticuloPendienteDto
{
    public required string Descripcion { get; init; }

    public required int Cantidad { get; init; }

    public required decimal PrecioOriginal { get; init; }

    /// <summary>Precio de catálogo, o <c>null</c> si el artículo está dado de baja: conserva el original (LQ-09).</summary>
    public required decimal? PrecioDeHoy { get; init; }
}
