namespace Retail.Application.DTOs.Ventas;

/// <summary>
/// Filtros de la pantalla Ventas (IU-15, VF-19). Todos son opcionales. Sin estados no se filtra por estado fiscal. El
/// servicio de consulta puede forzar algunos según el rol del actor (VF-13).
/// </summary>
public record class ConsultaVentasDto
{
    public int Pagina { get; init; } = 1;

    public int TamanoPagina { get; init; } = 20;

    /// <summary>Solo las ventas de este turno de caja.</summary>
    public int? IdTurno { get; init; }

    /// <summary>Fecha local desde la cual se listan las ventas (inclusive).</summary>
    public DateOnly? Desde { get; init; }

    /// <summary>Fecha local hasta la cual se listan las ventas (inclusive).</summary>
    public DateOnly? Hasta { get; init; }

    /// <summary>Estados fiscales a incluir; <see cref="EstadoFiscalVentaEnum.NoFacturada"/> es una venta sin comprobante.</summary>
    public IReadOnlyList<EstadoFiscalVentaEnum> Estados { get; init; } = [];

    /// <summary>Solo las ventas de este cliente.</summary>
    public int? IdCliente { get; init; }

    /// <summary>Solo la venta con este número.</summary>
    public int? NumeroVenta { get; init; }
}
