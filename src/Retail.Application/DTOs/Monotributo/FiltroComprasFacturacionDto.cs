using Retail.Application.DTOs.Reportes;

namespace Retail.Application.DTOs.Monotributo;

/// <summary>
/// Parámetros de la herramienta "Compras y facturación" (MM-27). Las fechas son días locales, ambos extremos incluidos
/// (D-9). Los valores por defecto son los del primer uso: por mes, período por período, solo facturas y umbral 100 %.
/// </summary>
public record class FiltroComprasFacturacionDto : FiltroPeriodoDto
{
    /// <summary>Meses de la ventana móvil por defecto: los 12 que mira ARCA.</summary>
    public const int MesesVentanaPorDefecto = 12;

    /// <summary>Umbral por defecto: las compras no deberían superar lo facturado.</summary>
    public const decimal UmbralPorDefecto = 100m;

    public AgrupacionTemporalEnum Agrupacion { get; init; } = AgrupacionTemporalEnum.Mes;

    public ModoAcumulacionEnum Modo { get; init; } = ModoAcumulacionEnum.PorPeriodo;

    /// <summary>Meses que suma cada punto con <see cref="ModoAcumulacionEnum.VentanaMovil"/>; se ignora en los otros modos.</summary>
    public int MesesVentana { get; init; } = MesesVentanaPorDefecto;

    /// <summary>
    /// Muestra también las compras con remito como una serie aparte. Nunca se suman a las facturadas: ARCA solo ve las
    /// facturas emitidas al CUIT del comercio (MM-28).
    /// </summary>
    public bool IncluirRemitos { get; init; }

    /// <summary>Porcentaje de lo facturado que las compras no deberían superar (100 = igualarlo).</summary>
    public decimal UmbralPorcentaje { get; init; } = UmbralPorDefecto;
}
