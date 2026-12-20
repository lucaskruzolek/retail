using Retail.Application.DTOs.Reportes;
using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Gastos;

/// <summary>Filtros de la lista de gastos: el período (días locales, extremos incluidos) y tres filtros opcionales.</summary>
public record class FiltroGastosDto : FiltroPeriodoDto
{
    public CategoriaGastoEnum? Categoria { get; init; }

    /// <summary><c>FACTURA</c> o <c>REMITO</c>; <c>null</c> trae ambos.</summary>
    public string? TipoComprobante { get; init; }

    public int? IdProveedor { get; init; }
}
