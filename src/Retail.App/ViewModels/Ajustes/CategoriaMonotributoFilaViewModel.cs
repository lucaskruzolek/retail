using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Retail.Application.DTOs.Monotributo;

namespace Retail.App.ViewModels.Ajustes;

/// <summary>
/// Una fila editable de la grilla de la escala del monotributo: la letra y los cuatro máximos de la categoría, como
/// texto con el formato es-AR del usuario. Se interpretan al guardar.
/// </summary>
public partial class CategoriaMonotributoFilaViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = new("es-AR");

    public CategoriaMonotributoFilaViewModel(CategoriaMonotributoDto categoria)
    {
        ArgumentNullException.ThrowIfNull(categoria);

        Letra = categoria.Letra;
        _topeIngresos = categoria.TopeIngresos.ToString("N2", CulturaArgentina);
        _superficieM2 = PerfilMonotributoViewModel.FormatearNumero(categoria.SuperficieM2);
        _energiaKwh = PerfilMonotributoViewModel.FormatearNumero(categoria.EnergiaKwh);
        _alquileres = categoria.Alquileres.ToString("N2", CulturaArgentina);
    }

    public char Letra { get; }

    [ObservableProperty]
    private string _topeIngresos;

    [ObservableProperty]
    private string _superficieM2;

    [ObservableProperty]
    private string _energiaKwh;

    [ObservableProperty]
    private string _alquileres;

    /// <summary>Arma el DTO de la categoría; <c>null</c> si algún máximo no es un número.</summary>
    public CategoriaMonotributoDto? ADto()
    {
        if (!PerfilMonotributoViewModel.TryLeer(TopeIngresos, out var tope)
            || !PerfilMonotributoViewModel.TryLeer(SuperficieM2, out var superficie)
            || !PerfilMonotributoViewModel.TryLeer(EnergiaKwh, out var energia)
            || !PerfilMonotributoViewModel.TryLeer(Alquileres, out var alquileres))
        {
            return null;
        }

        return new CategoriaMonotributoDto(Letra, tope, superficie, energia, alquileres);
    }
}
