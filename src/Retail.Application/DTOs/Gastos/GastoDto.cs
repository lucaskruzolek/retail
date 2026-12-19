using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Gastos;

/// <summary>Fila de la lista de gastos y respuesta de registrar o corregir.</summary>
public record class GastoDto
{
    public required int IdGasto { get; init; }

    public required DateTime FechaEmision { get; init; }

    public required decimal Monto { get; init; }

    public required CategoriaGastoEnum Categoria { get; init; }

    public required string Descripcion { get; init; }

    public required string TipoComprobante { get; init; }

    public required string NumeroComprobante { get; init; }

    public int? IdProveedor { get; init; }

    public string? ProveedorRazonSocial { get; init; }
}
