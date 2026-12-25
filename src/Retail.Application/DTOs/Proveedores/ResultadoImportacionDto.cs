namespace Retail.Application.DTOs.Proveedores;

/// <summary>
/// Resumen del proceso de importación masiva de planillas de distribuidores.
/// </summary>
public record class ResultadoImportacionDto
{
    public required int TotalFilasProcesadas { get; init; }
    public required int PreciosActualizados { get; init; }
    public required int NuevosRegistros { get; init; }
    public required int FilasConError { get; init; }
    public IReadOnlyList<string> ErroresDetalle { get; init; } = Array.Empty<string>();

    /// <summary>Los ítems que suma <see cref="NuevosRegistros"/>, en el orden de la planilla.</summary>
    public IReadOnlyList<ItemNuevoImportadoDto> NuevosDetalle { get; init; } = [];

    /// <summary>Los artículos de la tienda que suma <see cref="PreciosActualizados"/>, en el orden de la planilla.</summary>
    public IReadOnlyList<CambioPrecioImportadoDto> PreciosDetalle { get; init; } = [];

    public required TimeSpan TiempoTranscurrido { get; init; }

    /// <summary>La importación pidió clasificar el catálogo; la página del explorador lo orquesta (M-79).</summary>
    public bool ClasificaCatalogo { get; init; }
}
