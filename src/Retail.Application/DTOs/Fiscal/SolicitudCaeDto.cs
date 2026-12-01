using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Application.DTOs.Fiscal;

/// <summary>
/// Solicitud de CAE para un número reservado (FE-12). Viaja en términos del dominio: la traducción a los códigos de
/// ARCA (<c>CbteTipo</c>, <c>DocTipo</c>, <c>AlicIva</c>, concepto) es exclusiva de <c>ArcaClient</c> (FE-27, FE-28).
/// </summary>
public record class SolicitudCaeDto
{
    public required string CuitEmisor { get; init; }

    public required TipoComprobanteFiscalEnum TipoComprobante { get; init; }

    public required int PuntoVenta { get; init; }

    /// <summary>Número reservado y ya guardado antes de enviar (registro de intención).</summary>
    public required int Numero { get; init; }

    /// <summary>Fecha del comprobante: el día del intento en hora argentina (FE-18).</summary>
    public required DateOnly FechaComprobante { get; init; }

    /// <summary>Algún renglón es un servicio: ARCA lo informa como concepto "productos y servicios" (FE-19, FE-28).</summary>
    public required bool IncluyeServicios { get; init; }

    public required ReceptorFiscal Receptor { get; init; }

    public required DesgloseIva Desglose { get; init; }
}
