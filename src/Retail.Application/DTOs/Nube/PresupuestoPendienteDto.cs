namespace Retail.Application.DTOs.Nube;

/// <summary>
/// Presupuesto cotizado en la nube que todavía no se importó a Retail. Los precios, la fecha y el vencimiento son los que
/// se le informaron al cliente: Retail los respeta aunque el catálogo haya cambiado.
/// </summary>
public record class PresupuestoPendienteDto
{
    public required Guid Id { get; init; }

    public string? Titulo { get; init; }

    public int? IdCliente { get; init; }

    public required DateTime FechaEmisionUtc { get; init; }

    public required DateOnly FechaVencimiento { get; init; }

    public required decimal Total { get; init; }

    public required IReadOnlyList<RenglonPresupuestoPendienteDto> Renglones { get; init; }
}

public record class RenglonPresupuestoPendienteDto(int IdArticulo, string Descripcion, int Cantidad, decimal PrecioUnitario);
