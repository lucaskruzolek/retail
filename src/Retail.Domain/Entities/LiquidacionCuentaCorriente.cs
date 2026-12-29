using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;
using Retail.Domain.ValueObjects;

namespace Retail.Domain.Entities;

/// <summary>
/// Raíz de agregado de la cancelación conjunta de ventas de cuenta corriente (Módulo 5.10, RF-39). Registra qué ventas
/// se cobraron y a qué precio, y origina una única factura. Las ventas no se modifican (LQ-02). No cambia después de
/// creada.
/// </summary>
public class LiquidacionCuentaCorriente : BaseEntity, IAggregateRoot
{
    private readonly List<VentaLiquidada> _ventas = new();
    private readonly List<RenglonLiquidacion> _renglones = new();

    public int IdCliente { get; private set; }

    public int IdTurno { get; private set; }

    /// <summary>Quién liquidó y eligió el modo de precio.</summary>
    public int IdUsuario { get; private set; }

    /// <summary>Instante UTC.</summary>
    public DateTime FechaHora { get; private set; }

    public ModoPrecioLiquidacionEnum ModoPrecio { get; private set; }

    /// <summary>Lo que se había cargado en la cuenta por las ventas liquidadas.</summary>
    public decimal TotalOriginal { get; private set; }

    /// <summary>Lo que se cancela, con los precios del modo elegido.</summary>
    public decimal Total { get; private set; }

    /// <summary>Parte del total que integra la factura única: sin las ventas de solo cobro (LQ-18).</summary>
    public decimal TotalFacturable { get; private set; }

    /// <summary>Pagos anteriores que se aplicaron a esta liquidación (LQ-14).</summary>
    public decimal ACuentaAplicado { get; private set; }

    /// <summary>Cobranza de lo que faltaba pagar, o <c>null</c> si los pagos a cuenta cubrieron todo (LQ-16).</summary>
    public int? IdCobranza { get; private set; }

    public CobranzaCliente? Cobranza { get; private set; }

    public IReadOnlyCollection<VentaLiquidada> Ventas => _ventas.AsReadOnly();

    public IReadOnlyCollection<RenglonLiquidacion> Renglones => _renglones.AsReadOnly();

    /// <summary>Diferencia por actualizar los precios. Puede ser negativa.</summary>
    public decimal Ajuste => Total - TotalOriginal;

    /// <summary>Lo que falta cobrar después de aplicar los pagos a cuenta.</summary>
    public decimal ImporteACobrar => Total - ACuentaAplicado;

    protected LiquidacionCuentaCorriente()
    {
    }

    /// <summary>Calcula y registra la liquidación de ventas completas (LQ-03).</summary>
    /// <exception cref="DomainException">No hay ventas, hay repetidas o el modo no es válido.</exception>
    public static LiquidacionCuentaCorriente Registrar(
        int idCliente,
        int idTurno,
        int idUsuario,
        ModoPrecioLiquidacionEnum modo,
        IReadOnlyCollection<VentaALiquidar> ventas,
        decimal aCuentaDisponible,
        DateTime ahoraUtc)
    {
        ArgumentNullException.ThrowIfNull(ventas);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(idCliente);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(idTurno);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(idUsuario);
        ArgumentOutOfRangeException.ThrowIfNegative(aCuentaDisponible);
        ReglasLiquidacion.ExigirModo(modo);

        if (ventas.Count == 0)
        {
            throw new DomainException("Elija al menos una venta para liquidar.");
        }

        if (ventas.Select(v => v.IdVenta).Distinct().Count() != ventas.Count)
        {
            throw new DomainException("Una venta no puede figurar dos veces en la misma liquidación.");
        }

        var liquidacion = new LiquidacionCuentaCorriente
        {
            IdCliente = idCliente,
            IdTurno = idTurno,
            IdUsuario = idUsuario,
            FechaHora = ahoraUtc
        };

        foreach (var venta in ventas.OrderBy(v => v.FechaHora).ThenBy(v => v.IdVenta))
        {
            decimal importe = ReglasLiquidacion.CalcularImporte(venta, modo);
            liquidacion._ventas.Add(new VentaLiquidada(venta.IdVenta, venta.SoloCobro, venta.ImporteCuentaCorriente, importe));
            liquidacion._renglones.AddRange(
                ReglasLiquidacion.CalcularRenglones(venta, modo).Select(r => new RenglonLiquidacion(venta.IdVenta, r)));
        }

        liquidacion.TotalOriginal = liquidacion._ventas.Sum(v => v.ImporteOriginal);
        liquidacion.Total = liquidacion._ventas.Sum(v => v.ImporteLiquidado);
        liquidacion.TotalFacturable = liquidacion._renglones.Sum(r => r.Importe);
        liquidacion.ACuentaAplicado = ReglasLiquidacion.AplicarACuenta(aCuentaDisponible, liquidacion.Total);

        // Si actualizar no cambió nada, no hubo nada que elegir (LQ-06).
        liquidacion.ModoPrecio = liquidacion.Ajuste == 0m ? ModoPrecioLiquidacionEnum.Original : modo;

        return liquidacion;
    }

    /// <summary>Vincula la cobranza de lo que faltaba pagar.</summary>
    public void AsociarCobranza(CobranzaCliente cobranza)
    {
        ArgumentNullException.ThrowIfNull(cobranza);

        if (cobranza.IdCliente != IdCliente || cobranza.Monto != ImporteACobrar)
        {
            throw new DomainException("La cobranza no corresponde a esta liquidación.");
        }

        Cobranza = cobranza;
    }
}
