using Retail.Domain.ValueObjects;

namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Formato de planilla recordado de un proveedor: columnas de cada dato y fila de encabezado. Las columnas opcionales
/// son <c>null</c> cuando la planilla no las trae.
/// </summary>
public record class FormatoPlanillaDto
{
    public required string ColumnaCodigo { get; init; }
    public required string ColumnaDescripcion { get; init; }
    public required string ColumnaPrecioCosto { get; init; }
    public string? ColumnaCodigoBarras { get; init; }
    public string? ColumnaRubro { get; init; }
    public string? ColumnaCategoria { get; init; }
    public string? ColumnaMarca { get; init; }
    public required int FilaEncabezado { get; init; }

    /// <summary>Convierte el objeto de valor; devuelve <c>null</c> si el proveedor no tiene formato.</summary>
    public static FormatoPlanillaDto? Desde(FormatoPlanilla? formato)
    {
        if (formato is null)
        {
            return null;
        }

        return new FormatoPlanillaDto
        {
            ColumnaCodigo = formato.ColumnaCodigo,
            ColumnaDescripcion = formato.ColumnaDescripcion,
            ColumnaPrecioCosto = formato.ColumnaPrecioCosto,
            ColumnaCodigoBarras = formato.ColumnaCodigoBarras,
            ColumnaRubro = formato.ColumnaRubro,
            ColumnaCategoria = formato.ColumnaCategoria,
            ColumnaMarca = formato.ColumnaMarca,
            FilaEncabezado = formato.FilaEncabezado
        };
    }
}
