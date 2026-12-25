using CommunityToolkit.Mvvm.ComponentModel;
using Retail.Application.DTOs.Proveedores;

namespace Retail.App.ViewModels.Proveedores;

/// <summary>
/// Detalle de una importación terminada: los ítems que la planilla agregó al catálogo del proveedor y los artículos de
/// la tienda cuyo precio cambió. Solo muestra lo que ya trae el resultado; no consulta la base.
/// </summary>
public partial class DetalleImportacionViewModel : ObservableObject
{
    /// <summary>Sección visible: cambios de precio (<c>true</c>) o ítems nuevos (<c>false</c>).</summary>
    [ObservableProperty]
    private bool _mostrandoPrecios;

    public DetalleImportacionViewModel(ResultadoImportacionDto resultado)
    {
        ArgumentNullException.ThrowIfNull(resultado);

        Nuevos = resultado.NuevosDetalle;
        Precios = resultado.PreciosDetalle;
        TextoNuevos = $"Nuevos ({Nuevos.Count:N0})";
        TextoPrecios = $"Precios actualizados ({Precios.Count:N0})";

        // Los cambios de precio son lo que hay que revisar en una reimportación; si no hubo, se abre en los nuevos.
        _mostrandoPrecios = Precios.Count > 0;
    }

    public IReadOnlyList<ItemNuevoImportadoDto> Nuevos { get; }

    public IReadOnlyList<CambioPrecioImportadoDto> Precios { get; }

    public string TextoNuevos { get; }

    public string TextoPrecios { get; }
}
