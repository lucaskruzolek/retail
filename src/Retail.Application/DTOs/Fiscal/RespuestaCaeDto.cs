namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Resultado interpretado de una solicitud de CAE. <see cref="Cae"/>, <see cref="FechaVtoCae"/> y
/// <see cref="NumeroComprobante"/> solo tienen valor cuando el resultado es <see cref="ResultadoSolicitudFiscalEnum.Autorizado"/>.
/// </summary>
public record class RespuestaCaeDto
{
    public required ResultadoSolicitudFiscalEnum Resultado { get; init; }

    public string? Cae { get; init; }

    public DateOnly? FechaVtoCae { get; init; }

    public int? NumeroComprobante { get; init; }

    /// <summary>Motivo legible del rechazo o de la falla, tal como lo informó ARCA o el transporte.</summary>
    public string? Motivo { get; init; }

    /// <summary>Códigos de error u observación de ARCA (por ejemplo, "10016").</summary>
    public IReadOnlyList<string> Codigos { get; init; } = [];
}
