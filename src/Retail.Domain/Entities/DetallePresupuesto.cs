using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Renglón de un presupuesto. Entidad interna del agregado <see cref="Presupuesto"/>: solo se crea y se modifica
/// a través de <see cref="Presupuesto.Emitir"/>.
/// </summary>
/// <remarks>
/// La descripción y el precio pactado son una foto del artículo al emitir (PS-11): si el artículo se renombra o
/// cambia de precio después, el documento entregado al cliente sigue diciendo lo mismo.
/// </remarks>
public class DetallePresupuesto : BaseEntity
{
    public const int LongitudMaximaDescripcion = 200;

    public int IdPresupuesto { get; private set; }

    public Presupuesto? Presupuesto { get; private set; }

    public int IdArticulo { get; private set; }

    public Articulo? Articulo { get; private set; }

    public string Descripcion { get; private set; } = string.Empty;

    public int Cantidad { get; private set; }

    public decimal PrecioUnitarioPactado { get; private set; }

    public TipoDescuentoEnum? TipoDescuento { get; private set; }

    public decimal? ValorDescuento { get; private set; }

    /// <summary>Importe descontado sobre la línea completa (DC-02).</summary>
    public decimal MontoDescuento { get; private set; }

    /// <summary>
    /// Cantidad por precio pactado menos el descuento (DC-11). Se persiste y se recalcula cuando cambia la cantidad.
    /// </summary>
    public decimal SubtotalItem { get; private set; }

    /// <summary>Descuento de la línea, o <c>null</c>.</summary>
    public DescuentoComercial? DescuentoComercial => DescuentoComercial.Desde(TipoDescuento, ValorDescuento);

    protected DetallePresupuesto() { }

    internal DetallePresupuesto(int idArticulo, string descripcion, int cantidad, decimal precioUnitarioPactado, DescuentoComercial? descuento)
    {
        IdArticulo = idArticulo;
        Descripcion = descripcion;
        Cantidad = cantidad;
        PrecioUnitarioPactado = precioUnitarioPactado;
        TipoDescuento = descuento?.Tipo;
        ValorDescuento = descuento?.Valor;
        RecalcularImporte();
    }

    internal void SumarCantidad(int cantidad)
    {
        Cantidad = checked(Cantidad + cantidad);
        RecalcularImporte();
    }

    private void RecalcularImporte()
    {
        var bruto = Cantidad * PrecioUnitarioPactado;
        MontoDescuento = DescuentoComercial?.CalcularSobre(bruto) ?? 0m;
        SubtotalItem = bruto - MontoDescuento;
    }
}
