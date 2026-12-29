using Retail.Domain.Common;
using Retail.Domain.Enums;

namespace Retail.Domain.Entities;

/// <summary>
/// Renglón facturable de una liquidación. Guarda el precio original y el aplicado (LQ-07). Entidad interna de
/// <see cref="LiquidacionCuentaCorriente"/>.
/// </summary>
public class RenglonLiquidacion : BaseEntity
{
    public const int LongitudMaximaDescripcion = 200;

    public int IdLiquidacion { get; private set; }

    public int IdVenta { get; private set; }

    public int IdArticulo { get; private set; }

    /// <summary>Foto de la descripción al liquidar.</summary>
    public string Descripcion { get; private set; } = string.Empty;

    public int Cantidad { get; private set; }

    public decimal PrecioOriginal { get; private set; }

    public decimal PrecioAplicado { get; private set; }

    /// <summary>Descuento de la línea más la parte del descuento general de su venta (LQ-11).</summary>
    public decimal Bonificacion { get; private set; }

    public decimal Importe { get; private set; }

    /// <summary>Tratamiento de IVA guardado al vender (FE-07).</summary>
    public TratamientoIvaEnum TratamientoIva { get; private set; }

    protected RenglonLiquidacion()
    {
    }

    internal RenglonLiquidacion(int idVenta, ReglasLiquidacion.RenglonCalculado calculado)
    {
        IdVenta = idVenta;
        IdArticulo = calculado.Articulo.IdArticulo;
        Descripcion = calculado.Articulo.Descripcion;
        Cantidad = calculado.Articulo.Cantidad;
        PrecioOriginal = calculado.Articulo.PrecioOriginal;
        PrecioAplicado = calculado.PrecioAplicado;
        Bonificacion = calculado.Bonificacion;
        Importe = calculado.Importe;
        TratamientoIva = calculado.Articulo.TratamientoIva;
    }
}
