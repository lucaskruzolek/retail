using CommunityToolkit.Mvvm.ComponentModel;
using Retail.Application.DTOs.Articulos;

namespace Retail.App.ViewModels.Ventas;

/// <summary>
/// Fila del desplegable del buscador del POS: el artículo y su casilla para agregar varios de una vez.
/// </summary>
public partial class ResultadoBusquedaViewModel : ObservableObject
{
    public ResultadoBusquedaViewModel(ArticuloVentaDto articulo)
    {
        Articulo = articulo;
    }

    public ArticuloVentaDto Articulo { get; }

    [ObservableProperty]
    private bool _marcado;
}
