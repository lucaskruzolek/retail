using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>Resultado de consultar en ARCA si un número concreto de un talonario está autorizado (sección 8.2).</summary>
public enum ResultadoConsultaComprobanteEnum
{
    /// <summary>El número está autorizado: se informan sus datos para verificarlos contra la foto del comprobante.</summary>
    Existe = 1,

    /// <summary>El número es mayor que el último autorizado: es seguro que no existe.</summary>
    NoExiste = 2,

    /// <summary>La consulta falló o fue ambigua: no se puede concluir nada.</summary>
    Indeterminado = 3
}

/// <summary>
/// Datos de un comprobante consultado en ARCA. Los campos del comprobante solo tienen valor cuando
/// <see cref="Resultado"/> es <see cref="ResultadoConsultaComprobanteEnum.Existe"/>. El documento del receptor viene ya
/// traducido a los enums del dominio (nulo si el comprobante se emitió a un consumidor final sin identificar).
/// </summary>
public record class ResultadoConsultaComprobanteDto
{
    public required ResultadoConsultaComprobanteEnum Resultado { get; init; }

    public string? Cae { get; init; }

    public DateOnly? FechaVtoCae { get; init; }

    public DateOnly? FechaComprobante { get; init; }

    public decimal? ImporteTotal { get; init; }

    public TipoDocumentoEnum? TipoDocumentoReceptor { get; init; }

    public string? NumeroDocumentoReceptor { get; init; }

    public string? Motivo { get; init; }
}
