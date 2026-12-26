namespace Retail.Application.DTOs.Nube;

/// <summary>Resultado de traer las listas y los presupuestos creados en la nube.</summary>
public record class ResultadoImportacionNubeDto
{
    public int ListasImportadas { get; init; }

    public int PresupuestosImportados { get; init; }

    /// <summary>Motivos de lo que Retail no aceptó: no se vuelve a intentar.</summary>
    public IReadOnlyList<string> Rechazos { get; init; } = [];

    /// <summary>Pendientes que fallaron por un problema técnico: siguen en la nube y se reintentan la próxima vez.</summary>
    public IReadOnlyList<FalloImportacionNubeDto> Fallidos { get; init; } = [];

    public bool HayNovedades => ListasImportadas + PresupuestosImportados > 0;
}

public record class FalloImportacionNubeDto(string Pendiente, Exception Causa);
