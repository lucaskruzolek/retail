using Retail.Application.DTOs.Common;

namespace Retail.Application.DTOs.Listas;

/// <summary>
/// Detalle de una lista de artículos con precios del catálogo de hoy.
/// </summary>
public record class ListaDto
{
    public required int IdLista { get; init; }

    public required string Nombre { get; init; }

    /// <summary>Instante UTC de la última modificación: es el valor que la pantalla devuelve como <c>FechaModificacionLeida</c>.</summary>
    public required DateTime FechaModificacion { get; init; }

    /// <summary>Observaciones internas opcionales: no se imprimen ni se exportan.</summary>
    public string? Observaciones { get; init; }

    public required IReadOnlyList<RenglonListaDto> Renglones { get; init; }

    /// <summary>Suma de los subtotales de los renglones disponibles, calculada por la consulta con el precio de hoy.</summary>
    /// <summary>Descuento general de la lista, o <c>null</c> (DC-10).</summary>
    public DescuentoDto? Descuento { get; init; }

    /// <summary>Importe del descuento general al precio de hoy.</summary>
    public decimal MontoDescuento { get; init; }

    /// <summary>Total con los descuentos de las líneas y el general.</summary>
    public required decimal TotalEstimado { get; init; }
}
