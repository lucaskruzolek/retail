using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Retail.Application.DTOs.Liquidaciones;

namespace Retail.App.ViewModels.Clientes;

/// <summary>Venta de cuenta corriente sin cancelar en el diálogo de liquidación (RF-39).</summary>
public partial class VentaPendienteFila : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    public VentaPendienteFila(VentaPendienteDto venta)
    {
        Venta = venta ?? throw new ArgumentNullException(nameof(venta));
        Articulos = venta.Articulos.Select(a => new ArticuloPendienteFila(a)).ToList();
    }

    public VentaPendienteDto Venta { get; }

    public IReadOnlyList<ArticuloPendienteFila> Articulos { get; }

    /// <summary>La venta entra en la liquidación.</summary>
    [ObservableProperty]
    private bool _elegida = true;

    /// <summary>Muestra los artículos debajo de la fila.</summary>
    [ObservableProperty]
    private bool _desplegada;

    public string FechaTexto =>
        DateTime.SpecifyKind(Venta.FechaHora, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy", CulturaArgentina);

    public string VentaTexto => Venta.IdVenta.ToString(CulturaArgentina);

    public string ImporteOriginalTexto => Venta.ImporteOriginal.ToString("C2", CulturaArgentina);

    public string ImporteActualizadoTexto => Venta.SoloCobro ? "Sin cambio" : Venta.ImporteActualizado.ToString("C2", CulturaArgentina);

    /// <summary>Por qué la venta se cobra fuera de la factura única, o vacío (LQ-18).</summary>
    public string Aclaracion => !Venta.SoloCobro ? string.Empty : Venta.TieneComprobante ? "Ya facturada" : "Pago mixto";

    public bool TieneAclaracion => Venta.SoloCobro;

    /// <summary>Tiene un artículo dado de baja, que conserva su precio original (LQ-09).</summary>
    public bool TieneArticuloDeBaja => !Venta.SoloCobro && Venta.Articulos.Any(a => a.PrecioDeHoy is null);
}

/// <summary>Artículo de una venta pendiente, con el precio de entonces y el de hoy.</summary>
public sealed class ArticuloPendienteFila(ArticuloPendienteDto articulo)
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    public string DescripcionTexto => $"{articulo.Cantidad} x {articulo.Descripcion}";

    public string PrecioOriginalTexto => articulo.PrecioOriginal.ToString("C2", CulturaArgentina);

    public string PrecioDeHoyTexto => articulo.PrecioDeHoy?.ToString("C2", CulturaArgentina) ?? "Dado de baja";
}
