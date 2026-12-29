using System.Globalization;
using Retail.App.Converters;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Clientes;

/// <summary>Liquidación anterior del cliente, con las acciones que admite según su factura (RF-39).</summary>
public sealed class LiquidacionFila(LiquidacionFilaDto liquidacion, bool facturacionActiva)
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    public int IdLiquidacion => liquidacion.IdLiquidacion;

    public string NumeroTexto => IdLiquidacion.ToString(CulturaArgentina);

    public string FechaTexto =>
        DateTime.SpecifyKind(liquidacion.FechaHora, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", CulturaArgentina);

    public string VentasTexto => liquidacion.CantidadVentas.ToString(CulturaArgentina);

    public string PreciosTexto => EnumATextoConverter.ATexto(liquidacion.ModoPrecio);

    public string TotalTexto => liquidacion.Total.ToString("C2", CulturaArgentina);

    public string FacturaTexto => liquidacion.EstadoComprobante switch
    {
        EstadoComprobanteFiscalEnum.Autorizado => liquidacion.NumeroComprobante ?? "Autorizada",
        EstadoComprobanteFiscalEnum.Rechazado => "Rechazada",
        null => "Sin factura",
        _ => "Pendiente"
    };

    public bool PuedeDescargar => liquidacion.EstadoComprobante == EstadoComprobanteFiscalEnum.Autorizado;

    public bool PuedeFacturar => facturacionActiva && liquidacion is { EstadoComprobante: null, TotalFacturable: > 0m };
}
