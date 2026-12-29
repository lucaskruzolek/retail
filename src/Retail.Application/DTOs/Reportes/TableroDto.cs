namespace Retail.Application.DTOs.Reportes;

/// <summary>Tablero gerencial (RF-24, RF-25): indicadores del período comparados con el período anterior.</summary>
public record class TableroDto : ResultadoReporteDto
{
    public override string Titulo => "Tablero gerencial";

    public required FiltroPeriodoDto Filtro { get; init; }

    public DateOnly DesdeAnterior { get; init; }

    public DateOnly HastaAnterior { get; init; }

    public required IndicadorDto TotalVendido { get; init; }

    public required IndicadorDto CantidadVentas { get; init; }

    /// <summary>
    /// Margen bruto de los productos: el de los servicios no es calculable, así que no entra (ni en $ ni en %). Lo que
    /// dejan los servicios se ve en <see cref="IngresosServicios"/>.
    /// </summary>
    public required IndicadorDto MargenBruto { get; init; }

    /// <summary>Ingreso neto de los servicios (fotocopias, anillados), comparado con el período anterior.</summary>
    public IndicadorDto IngresosServicios { get; init; } = new();

    /// <summary>Gastos del negocio del período (factura y remito), comparados con el período anterior (G-9).</summary>
    public IndicadorDto Gastos { get; init; } = new();

    /// <summary>
    /// Diferencia cobrada al liquidar cuentas corrientes con precios actualizados (RF-39), por fecha de liquidación. Puede ser
    /// negativa. Va aparte porque no pertenece a la venta de ningún artículo del período.
    /// </summary>
    public IndicadorDto AjustesCuentaCorriente { get; init; } = new();

    /// <summary>
    /// Resultado del período: margen bruto de los productos más ingresos por servicios y ajustes de
    /// cuenta corriente, menos los gastos. Las compras no
    /// se restan: el margen ya descuenta el costo de lo vendido, y restarlas lo contaría dos veces (G-9).
    /// </summary>
    public IndicadorDto ResultadoDelPeriodo { get; init; } = new();

    /// <summary>Margen sobre lo vendido en el período; <c>null</c> si no hubo ventas.</summary>
    public decimal? MargenPorcentual { get; init; }

    public decimal? MargenPorcentualAnterior { get; init; }

    /// <summary>Diferencia en puntos porcentuales; <c>null</c> si alguno de los dos márgenes es <c>null</c>.</summary>
    public decimal? VariacionMargenPuntos { get; init; }

    public int ArticulosBajoStockMinimo { get; init; }

    public decimal ValorizacionInventarioCosto { get; init; }

    public IReadOnlyList<PuntoVentasDto> EvolucionVentas { get; init; } = [];

    public AgrupacionTemporalEnum AgrupacionEvolucion { get; init; }

    public IReadOnlyList<RentabilidadFilaDto> MargenPorCategoria { get; init; } = [];
}
