using System.Globalization;
using Retail.App.Converters;
using Retail.App.Services;
using Retail.Application.DTOs.Ventas;
using Retail.Domain.Enums;

namespace Retail.App.ViewModels.Ventas;

/// <summary>
/// Fila de la grilla de la pantalla Ventas (IU-15): una venta con su estado fiscal y lo que la pantalla necesita para
/// mostrarla y decidir qué acciones ofrece. Es una proyección de solo lectura: la fila se vuelve a leer del servidor
/// tras cada acción, así que nunca queda desfasada.
/// </summary>
public sealed class VentaFilaViewModel
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    private readonly bool _facturacionActiva;
    private readonly bool _esGerente;

    public VentaFilaViewModel(VentaFilaDto venta, bool facturacionActiva, bool esGerente)
    {
        Venta = venta ?? throw new ArgumentNullException(nameof(venta));
        _facturacionActiva = facturacionActiva;
        _esGerente = esGerente;
    }

    public VentaFilaDto Venta { get; }

    public int IdVenta => Venta.IdVenta;

    public int IdTurno => Venta.IdTurno;

    public EstadoFiscalVentaEnum EstadoFiscal => Venta.EstadoFiscal;

    /// <summary>Número de venta: es un código, la grilla lo muestra en monoespaciada.</summary>
    /// <summary>Liquidación que incluye la venta: su factura es la de la fila, y se emite desde Clientes (RF-39).</summary>
    public int? IdLiquidacion => Venta.IdLiquidacion;

    public string VentaTexto => IdVenta.ToString(CulturaArgentina);

    public string FechaTexto => ConversionHora.AHoraLocal(Venta.Fecha).ToString("dd/MM/yyyy HH:mm", CulturaArgentina);

    public string Cliente => Venta.Cliente;

    public decimal Total => Venta.Total;

    /// <summary>Medios de pago en texto legible ("Efectivo, Tarjeta de débito").</summary>
    public string MediosTexto => string.Join(", ", Venta.Medios.Select(m => EnumATextoConverter.ATexto(m)));

    /// <summary>Clave de la variante del badge en la plantilla de la vista.</summary>
    public string EstadoVisual => EstadoFiscal.ToString();

    public string EstadoTexto => EstadoFiscal switch
    {
        EstadoFiscalVentaEnum.NoFacturada => "No facturada",
        EstadoFiscalVentaEnum.Pendiente => "Pendiente de emisión",
        EstadoFiscalVentaEnum.Incierta => "Incierta",
        EstadoFiscalVentaEnum.Rechazada => "Rechazada",
        EstadoFiscalVentaEnum.Autorizada => TextoComprobante,
        _ => EstadoFiscal.ToString()
    };

    public string EstadoDetalle => EstadoFiscal switch
    {
        EstadoFiscalVentaEnum.NoFacturada => "La venta no tiene factura. Puede emitirla desde la acción de la fila.",
        EstadoFiscalVentaEnum.Pendiente => "La factura todavía no se emitió. Se resuelve desde la Consola fiscal.",
        EstadoFiscalVentaEnum.Incierta => "No se sabe si ARCA autorizó la factura. Se resuelve desde la Consola fiscal.",
        EstadoFiscalVentaEnum.Rechazada => "ARCA rechazó la factura. Se resuelve desde la Consola fiscal.",
        EstadoFiscalVentaEnum.Autorizada => string.IsNullOrWhiteSpace(Venta.Cae) ? "Factura autorizada por ARCA." : $"Factura autorizada por ARCA. CAE {Venta.Cae}.",
        _ => string.Empty
    };

    /// <summary>"Factura B 00003-00000127", o solo el tipo si el comprobante todavía no tiene número.</summary>
    public string TextoComprobante
    {
        get
        {
            var tipo = Venta.TipoComprobante switch
            {
                TipoComprobanteFiscalEnum.FacturaA => "Factura A",
                TipoComprobanteFiscalEnum.FacturaB => "Factura B",
                TipoComprobanteFiscalEnum.FacturaC => "Factura C",
                _ => "Factura"
            };

            return Venta.NumeroComprobanteFormateado is { } numero ? $"{tipo} {numero}" : tipo;
        }
    }

    /// <summary>Se factura una venta sin comprobante, y solo si el comercio tiene la facturación activa (VF-07, FE-31).</summary>
    public bool PuedeFacturar => EstadoFiscal == EstadoFiscalVentaEnum.NoFacturada && _facturacionActiva && IdLiquidacion is null;

    public bool PuedeDescargarFactura => EstadoFiscal == EstadoFiscalVentaEnum.Autorizada;

    /// <summary>La Consola fiscal es del Gerente y solo lista lo que ARCA no autorizó.</summary>
    public bool PuedeVerEnConsola => _esGerente
        && EstadoFiscal is EstadoFiscalVentaEnum.Pendiente or EstadoFiscalVentaEnum.Incierta or EstadoFiscalVentaEnum.Rechazada;

    /// <summary>Nombre que propone el cuadro de guardado: "Factura B 00003-00000127.pdf".</summary>
    public string NombreArchivoFactura => $"{TextoComprobante}.pdf";
}
