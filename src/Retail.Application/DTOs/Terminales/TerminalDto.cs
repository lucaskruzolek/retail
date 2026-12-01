namespace Retail.Application.DTOs.Terminales;

/// <summary>
/// Datos visibles de una terminal (puesto de trabajo) del local.
/// </summary>
public record class TerminalDto
{
    public required int Id { get; init; }
    public required string Nombre { get; init; }
    public required string NombreEquipo { get; init; }

    /// <summary>Punto de venta fiscal asignado por el Gerente (FE-10), o nulo si todavía no tiene.</summary>
    public int? PuntoVenta { get; init; }
}
