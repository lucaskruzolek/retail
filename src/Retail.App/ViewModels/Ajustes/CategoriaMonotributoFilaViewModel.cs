using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Retail.Application.DTOs.Monotributo;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Una fila editable de la grilla de la escala del monotributo: la letra y el tope de ingresos de la categoría, como
/// texto con el formato es-AR del usuario. Se interpreta al guardar. La escala no guarda los máximos de superficie,
/// energía ni alquileres (MM-26).
/// </summary>
public partial class CategoriaMonotributoFilaViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    public CategoriaMonotributoFilaViewModel(CategoriaMonotributoDto categoria)
    {
        ArgumentNullException.ThrowIfNull(categoria);

        Letra = categoria.Letra;
        _topeIngresos = categoria.TopeIngresos.ToString("N2", CulturaArgentina);
    }

    public char Letra { get; }

    [ObservableProperty]
    private string _topeIngresos;

    /// <summary>Arma el DTO de la categoría; <c>null</c> si el tope no es un número.</summary>
    public CategoriaMonotributoDto? ADto()
    {
        return PerfilMonotributoViewModel.TryLeer(TopeIngresos, out var tope)
            ? new CategoriaMonotributoDto(Letra, tope)
            : null;
    }
}
