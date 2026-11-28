namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Último número autorizado de un talonario (punto de venta + tipo). Si la consulta falla, <see cref="Exitoso"/> es
/// falso y no se reserva ningún número: un fallo nunca se confunde con "talonario vacío".
/// </summary>
public record class ResultadoUltimoAutorizadoDto
{
    public required bool Exitoso { get; init; }

    /// <summary>Último número autorizado (0 si el talonario no tiene comprobantes). Solo vale si <see cref="Exitoso"/>.</summary>
    public int? Numero { get; init; }

    public string? Motivo { get; init; }
}
