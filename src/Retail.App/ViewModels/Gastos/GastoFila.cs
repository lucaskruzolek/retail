using Retail.App.ViewModels.Reportes;
using Retail.Application.DTOs.Gastos;

namespace Retail.App.ViewModels.Gastos;

/// <summary>Un gasto de la grilla, con sus textos ya formateados en es-AR.</summary>
public sealed class GastoFila
{
    public GastoFila(GastoDto gasto)
    {
        Datos = gasto ?? throw new ArgumentNullException(nameof(gasto));
    }

    public GastoDto Datos { get; }

    public int IdGasto => Datos.IdGasto;

    public string FechaTexto => Datos.FechaEmision.ToString("dd/MM/yyyy", FormatoReporte.Cultura);

    public string CategoriaTexto => TextosGasto.Categoria(Datos.Categoria);

    public string Descripcion => Datos.Descripcion;

    public string ProveedorTexto => Datos.ProveedorRazonSocial ?? "-";

    /// <summary>Tipo y número: "Factura 0001-00000123" o solo "Remito" cuando no tiene número.</summary>
    public string ComprobanteTexto
    {
        get
        {
            var tipo = Datos.TipoComprobante == "FACTURA" ? "Factura" : "Remito";
            return string.IsNullOrEmpty(Datos.NumeroComprobante) ? tipo : $"{tipo} {Datos.NumeroComprobante}";
        }
    }

    public string MontoTexto => FormatoReporte.Moneda(Datos.Monto);
}
