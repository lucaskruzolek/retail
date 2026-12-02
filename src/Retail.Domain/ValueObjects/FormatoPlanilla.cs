using Retail.Domain.Exceptions;

namespace Retail.Domain.ValueObjects;

/// <summary>
/// Formato de la planilla de un proveedor: qué columna trae cada dato y en qué fila están los encabezados. Se recuerda
/// después de una importación exitosa para precargar el diálogo la próxima vez. Es inmutable y se reemplaza entero; EF
/// Core lo mapea como <i>owned type</i> en las columnas de <c>PROVEEDORES</c>.
/// </summary>
public sealed class FormatoPlanilla
{
    /// <summary>Largo máximo del nombre de una columna.</summary>
    public const int LongitudMaximaColumna = 100;

    // Constructor sin parámetros para EF Core.
    private FormatoPlanilla()
    {
    }

    public string ColumnaCodigo { get; private set; } = string.Empty;

    public string ColumnaDescripcion { get; private set; } = string.Empty;

    public string ColumnaPrecioCosto { get; private set; } = string.Empty;

    /// <summary>Columna del código de barras; <c>null</c> si la planilla no la trae.</summary>
    public string? ColumnaCodigoBarras { get; private set; }

    public string? ColumnaRubro { get; private set; }

    public string? ColumnaCategoria { get; private set; }

    public string? ColumnaMarca { get; private set; }

    /// <summary>Fila de la hoja donde están los encabezados (el mismo número que muestra Excel).</summary>
    public int FilaEncabezado { get; private set; }

    /// <summary>
    /// Crea el formato recortando espacios. Las tres columnas obligatorias no pueden estar vacías; las opcionales
    /// vacías pasan a <c>null</c>.
    /// </summary>
    /// <exception cref="DomainException">Falta una columna obligatoria, un nombre supera el máximo o la fila es menor que 1.</exception>
    public static FormatoPlanilla Crear(
        string columnaCodigo,
        string columnaDescripcion,
        string columnaPrecioCosto,
        string? columnaCodigoBarras,
        string? columnaRubro,
        string? columnaCategoria,
        string? columnaMarca,
        int filaEncabezado)
    {
        var codigo = Exigir(columnaCodigo, "código");
        var descripcion = Exigir(columnaDescripcion, "descripción");
        var precioCosto = Exigir(columnaPrecioCosto, "precio de costo");
        var codigoBarras = Opcional(columnaCodigoBarras, "código de barras");
        var rubro = Opcional(columnaRubro, "rubro");
        var categoria = Opcional(columnaCategoria, "categoría");
        var marca = Opcional(columnaMarca, "marca");

        if (filaEncabezado < 1)
        {
            throw new DomainException("La fila de encabezado debe ser 1 o mayor.");
        }

        return new FormatoPlanilla
        {
            ColumnaCodigo = codigo,
            ColumnaDescripcion = descripcion,
            ColumnaPrecioCosto = precioCosto,
            ColumnaCodigoBarras = codigoBarras,
            ColumnaRubro = rubro,
            ColumnaCategoria = categoria,
            ColumnaMarca = marca,
            FilaEncabezado = filaEncabezado
        };
    }

    private static string Exigir(string? valor, string nombre)
    {
        var recortado = valor?.Trim();
        if (string.IsNullOrEmpty(recortado))
        {
            throw new DomainException($"La columna de {nombre} es obligatoria.");
        }

        return ValidarLargo(recortado, nombre);
    }

    private static string? Opcional(string? valor, string nombre)
    {
        var recortado = valor?.Trim();
        return string.IsNullOrEmpty(recortado) ? null : ValidarLargo(recortado, nombre);
    }

    private static string ValidarLargo(string valor, string nombre)
    {
        if (valor.Length > LongitudMaximaColumna)
        {
            throw new DomainException($"La columna de {nombre} no puede superar los {LongitudMaximaColumna} caracteres.");
        }

        return valor;
    }
}
