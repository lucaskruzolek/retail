using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Raíz de Agregado que representa una transacción de venta formalizada en el mostrador (RF-09).
/// Sus ítems y pagos solo se modifican a través de esta raíz, que mantiene los totales consistentes.
/// Referencia al artículo, al turno y al cliente por identidad: el stock, la caja y la cuenta corriente
/// pertenecen a otros agregados y se modifican desde la capa de Aplicación.
/// </summary>
public class Venta : BaseEntity, IAggregateRoot
{
    private readonly List<DetalleVenta> _detalles = new();
    private readonly List<PagoVenta> _pagos = new();

    public int IdTurno { get; private set; }

    public TurnoCaja? TurnoCaja { get; private set; }

    public int IdUsuario { get; private set; }

    public Usuario? Usuario { get; private set; }

    /// <summary>
    /// Cliente asociado a la venta. <c>null</c> representa al Consumidor Final (RF-09).
    /// </summary>
    public int? IdCliente { get; private set; }

    public Cliente? Cliente { get; private set; }

    public int? IdPresupuestoOrigen { get; private set; }

    public Presupuesto? PresupuestoOrigen { get; private set; }

    /// <summary>
    /// Lista de artículos desde la que se armó el ticket (trazabilidad, decisiones L-09/L-20). A diferencia de
    /// <see cref="IdPresupuestoOrigen"/> no tiene índice único: una lista se puede vender infinitas veces. La
    /// cantidad de ventas se calcula en SQL y no se guarda en la lista, así dos cajas que venden la misma lista
    /// nunca chocan por <c>RowVersion</c>.
    /// </summary>
    public int? IdListaOrigen { get; private set; }

    public ListaArticulos? ListaOrigen { get; private set; }

    public DateTime FechaHora { get; private set; } = DateTime.UtcNow;

    public decimal Subtotal { get; private set; }

    public TipoDescuentoEnum? TipoDescuento { get; private set; }

    public decimal? ValorDescuento { get; private set; }

    /// <summary>Importe del descuento general, ya calculado sobre el <see cref="Subtotal"/> (DC-03, DC-09).</summary>
    public decimal Descuento { get; private set; }

    /// <summary>Suma de los descuentos de las líneas (DC-12).</summary>
    public decimal DescuentoItems { get; private set; }

    /// <summary>Descuento general, o <c>null</c>.</summary>
    public DescuentoComercial? DescuentoComercial => DescuentoComercial.Desde(TipoDescuento, ValorDescuento);

    public decimal Total { get; private set; }

    /// <summary>
    /// Instante UTC en que se canceló la parte de cuenta corriente, o <c>null</c> si sigue pendiente o no la hubo
    /// (RF-39). Es el único dato de la venta que cambia después del cobro.
    /// </summary>
    public DateTime? CuentaCorrienteCanceladaEn { get; private set; }

    public IReadOnlyCollection<DetalleVenta> Detalles => _detalles.AsReadOnly();

    public IReadOnlyCollection<PagoVenta> Pagos => _pagos.AsReadOnly();

    public decimal TotalPagado => _pagos.Sum(p => p.Monto);

    /// <summary>
    /// Pagos que ingresan como efectivo a la gaveta del turno.
    /// </summary>
    public decimal TotalEfectivo => _pagos.Where(p => p.MedioPago == MedioPagoEnum.Efectivo).Sum(p => p.Monto);

    /// <summary>
    /// Pagos que se imputan como deuda del cliente: no ingresan dinero a la caja.
    /// </summary>
    public decimal TotalCuentaCorriente => _pagos.Where(p => p.MedioPago == MedioPagoEnum.CuentaCorriente).Sum(p => p.Monto);

    /// <summary>
    /// Pagos con tarjeta o transferencia, que se concilian con el cierre de lote (RF-15).
    /// </summary>
    public decimal TotalElectronico => TotalPagado - TotalEfectivo - TotalCuentaCorriente;

    protected Venta() { }

    public static Venta Registrar(int idTurno, int idUsuario, int? idCliente, int? idPresupuestoOrigen = null, int? idListaOrigen = null)
    {
        if (idTurno <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idTurno), "La venta debe pertenecer a un turno de caja válido.");
        }

        if (idUsuario <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idUsuario), "La venta debe registrar al usuario que la realiza.");
        }

        if (idCliente is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idCliente), "El identificador del cliente no es válido.");
        }

        if (idPresupuestoOrigen is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idPresupuestoOrigen), "El identificador del presupuesto de origen no es válido.");
        }

        if (idListaOrigen is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(idListaOrigen), "El identificador de la lista de origen no es válido.");
        }

        // Decisiones L-15/L-21: un ticket nunca queda vinculado a un presupuesto y a una lista a la vez.
        if (idPresupuestoOrigen.HasValue && idListaOrigen.HasValue)
        {
            throw new DomainException("Una venta no puede originarse a la vez en un presupuesto y en una lista.");
        }

        return new Venta
        {
            IdTurno = idTurno,
            IdUsuario = idUsuario,
            IdCliente = idCliente,
            IdPresupuestoOrigen = idPresupuestoOrigen,
            IdListaOrigen = idListaOrigen,
            FechaHora = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Agrega un artículo al ticket. Si el artículo ya figura, suma la cantidad a la misma línea.
    /// El costo unitario es una foto del costo de reposición al momento de vender (RF-25): una línea
    /// no mezcla precios ni costos distintos. El tratamiento de IVA también es una foto (FE-07) y es obligatorio, para
    /// que ningún llamador lo olvide.
    /// </summary>
    public void AgregarItem(
        int idArticulo,
        int cantidad,
        decimal precioUnitario,
        decimal costoUnitario,
        TratamientoIvaEnum tratamientoIva,
        DescuentoComercial? descuento = null)
    {
        var existente = _detalles.FirstOrDefault(d => d.IdArticulo == idArticulo);
        if (existente != null)
        {
            if (existente.PrecioUnitario != precioUnitario)
            {
                throw new DomainException($"El artículo ID {idArticulo} ya figura en la venta con otro precio unitario.");
            }

            if (existente.CostoUnitario != costoUnitario)
            {
                throw new DomainException($"El artículo ID {idArticulo} ya figura en la venta con otro costo unitario.");
            }

            if (existente.TratamientoIva != tratamientoIva)
            {
                throw new DomainException($"El artículo ID {idArticulo} ya figura en la venta con otro tratamiento de IVA.");
            }

            if (existente.DescuentoComercial != descuento)
            {
                throw new DomainException($"El artículo ID {idArticulo} ya figura en la venta con otro descuento.");
            }

            existente.SumarCantidad(cantidad);
        }
        else
        {
            _detalles.Add(new DetalleVenta(idArticulo, cantidad, precioUnitario, costoUnitario, tratamientoIva, descuento));
        }

        RecalcularTotales();
    }

    /// <summary>
    /// Fija o quita (<c>null</c>) el descuento general. Su importe se recalcula con cada cambio de los ítems y se topa
    /// en el subtotal (DC-05).
    /// </summary>
    public void AplicarDescuento(DescuentoComercial? descuento)
    {
        TipoDescuento = descuento?.Tipo;
        ValorDescuento = descuento?.Valor;
        RecalcularTotales();
    }

    public void ImputarPago(MedioPagoEnum medioPago, decimal monto, string? referenciaPago = null)
    {
        if (medioPago == MedioPagoEnum.CuentaCorriente && IdCliente is null)
        {
            throw new CuentaCorrienteNoHabilitadaException("El Consumidor Final no puede pagar con cuenta corriente: asocie un cliente a la venta.");
        }

        _pagos.Add(new PagoVenta(medioPago, monto, referenciaPago));
    }

    /// <summary>
    /// Verifica que la venta pueda confirmarse: al menos un ítem y pagos que cubran exactamente el total.
    /// El vuelto del efectivo no forma parte de los pagos: se calcula en el mostrador.
    /// </summary>
    public void ValidarCierre()
    {
        if (_detalles.Count == 0)
        {
            throw new VentaVaciaException();
        }

        decimal totalPagado = TotalPagado;

        if (totalPagado < Total)
        {
            throw new MontoPagoInsuficienteException(Total, totalPagado);
        }

        if (totalPagado > Total)
        {
            throw new DomainException($"Los pagos imputados ({totalPagado:C}) superan el total de la venta ({Total:C}).");
        }
    }

    /// <summary>Marca cancelada la parte de cuenta corriente. Una venta se cancela una sola vez (LQ-03).</summary>
    public void CancelarCuentaCorriente(DateTime ahoraUtc)
    {
        if (CuentaCorrienteCanceladaEn is not null)
        {
            throw new DomainException($"La venta N.º {Id} ya está cancelada.");
        }

        CuentaCorrienteCanceladaEn = ahoraUtc;
    }

    private void RecalcularTotales()
    {
        Subtotal = _detalles.Sum(d => d.SubtotalItem);
        DescuentoItems = _detalles.Sum(d => d.MontoDescuento);
        Descuento = DescuentoComercial?.CalcularSobre(Subtotal) ?? 0m;
        Total = Subtotal - Descuento;
    }
}
