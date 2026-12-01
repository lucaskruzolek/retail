namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Resultado de consultar el padrón de ARCA. <see cref="Datos"/> solo tiene valor cuando <see cref="Estado"/> es
/// <see cref="EstadoConsultaPadronEnum.Encontrado"/>; <see cref="Motivo"/> explica los otros dos estados.
/// </summary>
public record class ResultadoConsultaPadronDto
{
    public required EstadoConsultaPadronEnum Estado { get; init; }

    public DatosPadronDto? Datos { get; init; }

    /// <summary>Observaciones para el usuario (clave inactiva, datos parciales, errores informados por ARCA).</summary>
    public IReadOnlyList<string> Advertencias { get; init; } = [];

    public string? Motivo { get; init; }
}
