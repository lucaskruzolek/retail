using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Retail.Application.DTOs.Articulos;

namespace Retail.App.ViewModels.Articulos;

/// <summary>
/// Elección de rubro y categoría para un grupo de artículos (RF-04). El artículo solo guarda la categoría: el rubro
/// acota la lista de categorías.
/// </summary>
public partial class CambiarCategoriaViewModel : ObservableObject
{
    private readonly IReadOnlyList<CategoriaDto> _todasLasCategorias;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Categorias), nameof(RubroSinCategorias))]
    private RubroDto? _rubroSeleccionado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AplicarCommand))]
    private CategoriaDto? _categoriaSeleccionada;

    public CambiarCategoriaViewModel(
        string titulo,
        string cantidadArticulos,
        IReadOnlyList<RubroDto> rubros,
        IReadOnlyList<CategoriaDto> categorias,
        int? idRubroInicial = null)
    {
        ArgumentNullException.ThrowIfNull(rubros);
        ArgumentNullException.ThrowIfNull(categorias);

        Titulo = titulo;
        Resumen = $"Se aplicará a {cantidadArticulos}.";
        Rubros = rubros.OrderBy(r => r.NombreRubro, StringComparer.CurrentCulture).ToList();
        _todasLasCategorias = categorias;
        RubroSeleccionado = Rubros.FirstOrDefault(r => r.IdRubro == idRubroInicial);
    }

    public event EventHandler? CierreSolicitado;

    public string Titulo { get; }

    public string Resumen { get; }

    public IReadOnlyList<RubroDto> Rubros { get; }

    public IReadOnlyList<CategoriaDto> Categorias => _todasLasCategorias
        .Where(c => c.IdRubro == RubroSeleccionado?.IdRubro)
        .OrderBy(c => c.NombreCategoria, StringComparer.CurrentCulture)
        .ToList();

    public bool RubroSinCategorias => RubroSeleccionado is not null && Categorias.Count == 0;

    /// <summary>Queda en null si se cancela.</summary>
    public int? IdCategoriaElegida { get; private set; }

    private bool PuedeAplicar => CategoriaSeleccionada is not null;

    [RelayCommand(CanExecute = nameof(PuedeAplicar))]
    private void Aplicar()
    {
        IdCategoriaElegida = CategoriaSeleccionada!.IdCategoria;
        CierreSolicitado?.Invoke(this, EventArgs.Empty);
    }

    partial void OnRubroSeleccionadoChanged(RubroDto? value)
    {
        CategoriaSeleccionada = null;
    }
}
