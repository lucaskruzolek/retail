namespace Retail.Application.DTOs.Monotributo;

/// <summary>Artículo activo cuyo precio de venta supera el precio unitario máximo del régimen (MM-13).</summary>
public record ArticuloSobrePrecioMaximoDto(int Id, string? Codigo, string Descripcion, decimal PrecioVenta);
