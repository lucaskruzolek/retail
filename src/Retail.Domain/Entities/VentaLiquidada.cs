using Retail.Domain.Common;

namespace Retail.Domain.Entities;

/// <summary>
/// Venta cancelada por una liquidación, con su importe original y el liquidado. Entidad interna de
/// <see cref="LiquidacionCuentaCorriente"/>.
/// </summary>
public class VentaLiquidada : BaseEntity
{
    public int IdLiquidacion { get; private set; }

    public int IdVenta { get; private set; }

    /// <summary>La venta se cobró a su importe original y no integra la factura única (LQ-18).</summary>
    public bool SoloCobro { get; private set; }

    public decimal ImporteOriginal { get; private set; }

    public decimal ImporteLiquidado { get; private set; }

    protected VentaLiquidada()
    {
    }

    internal VentaLiquidada(int idVenta, bool soloCobro, decimal importeOriginal, decimal importeLiquidado)
    {
        IdVenta = idVenta;
        SoloCobro = soloCobro;
        ImporteOriginal = importeOriginal;
        ImporteLiquidado = importeLiquidado;
    }
}
