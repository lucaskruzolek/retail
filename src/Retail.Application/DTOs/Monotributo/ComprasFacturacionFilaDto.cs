using Retail.Domain.Enums;

namespace Retail.Application.DTOs.Monotributo;

/// <summary>Un período de la herramienta "Compras y facturación" (MM-27), con los importes ya acumulados según el modo.</summary>
/// <param name="InicioPeriodo">El día, el lunes de la semana o el día 1 del mes.</param>
/// <param name="Facturado">Comprobantes autorizados del período, redondeado a centavos.</param>
/// <param name="ComprasFacturadas">Compras con factura del período, redondeado a centavos.</param>
/// <param name="Remitos">Compras con remito del período; 0 si el filtro no los pide.</param>
/// <param name="RelacionPorcentual">Compras facturadas sobre facturado, en %; <c>null</c> sin facturación.</param>
/// <param name="Estado">Resultado de comparar la relación con el umbral del filtro.</param>
/// <param name="Parcial">
/// El período no está completo dentro del filtro (por ejemplo, el mes en curso): su relación puede engañar y se dibuja
/// punteada.
/// </param>
public record ComprasFacturacionFilaDto(
    DateOnly InicioPeriodo,
    decimal Facturado,
    decimal ComprasFacturadas,
    decimal Remitos,
    decimal? RelacionPorcentual,
    EstadoRelacionComprasEnum Estado,
    bool Parcial);
