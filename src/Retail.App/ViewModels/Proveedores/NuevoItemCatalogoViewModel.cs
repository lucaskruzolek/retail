using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Proveedores;

/// <summary>
/// ViewModel del diálogo modal para dar de alta a mano un ítem en el catálogo de un proveedor. Sugiere los rubros,
/// categorías y marcas del comercio junto con los que ya traen las planillas del proveedor (estas suelen no traerlos).
/// Una marca del comercio la reconoce el motor de clasificación por su nombre; rubro y categoría se traducen con las
/// equivalencias del proveedor (RF-27, M-31). El usuario igual puede tipear un valor nuevo.
/// </summary>
public partial class NuevoItemCatalogoViewModel : ObservableObject
{
    private readonly IProveedorService _proveedorService;
    private readonly IRubroService _rubroService;
    private readonly ICategoriaService _categoriaService;
    private readonly IMarcaService _marcaService;
    private readonly ILogger<NuevoItemCatalogoViewModel> _logger;

    private ProveedorDto? _proveedor;

    // Pares (rubro, categoría) tal como los trae el proveedor; el rubro es el contexto de la categoría.
    private IReadOnlyList<(string? Rubro, string Categoria)> _categoriasConocidas = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloVentana))]
    private string _razonSocialProveedor = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private string _codigo = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private string _descripcion = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private decimal? _costo;

    [ObservableProperty]
    private string _codigoBarras = string.Empty;

    [ObservableProperty]
    private string _rubro = string.Empty;

    [ObservableProperty]
    private string _categoria = string.Empty;

    [ObservableProperty]
    private string _marca = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<string> _rubrosSugeridos = [];

    [ObservableProperty]
    private IReadOnlyList<string> _categoriasSugeridas = [];

    [ObservableProperty]
    private IReadOnlyList<string> _marcasSugeridas = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool _estaGuardando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    public NuevoItemCatalogoViewModel(
        IProveedorService proveedorService,
        IRubroService rubroService,
        ICategoriaService categoriaService,
        IMarcaService marcaService,
        ILogger<NuevoItemCatalogoViewModel> logger)
    {
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
        _rubroService = rubroService ?? throw new ArgumentNullException(nameof(rubroService));
        _categoriaService = categoriaService ?? throw new ArgumentNullException(nameof(categoriaService));
        _marcaService = marcaService ?? throw new ArgumentNullException(nameof(marcaService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string TituloVentana => $"Nuevo ítem — {RazonSocialProveedor}";

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>Verdadero si el usuario guardó el ítem y el diálogo se cerró con éxito.</summary>
    public bool DialogResult { get; private set; }

    /// <summary>Ítem creado por el servicio; nulo si el usuario canceló.</summary>
    public CatalogoProveedorDto? ItemCreado { get; private set; }

    /// <summary>
    /// Fija el proveedor del ítem y carga en segundo plano los valores de clasificación que ya trae su catálogo. Si la
    /// carga falla el diálogo sigue siendo usable: solo quedan sin sugerencias.
    /// </summary>
    public async Task InicializarAsync(ProveedorDto proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);

        _proveedor = proveedor;
        RazonSocialProveedor = proveedor.RazonSocial;

        // Las fuentes se consultan una por vez: comparten el DbContext, que no admite consultas en paralelo. Cada una
        // es una ayuda independiente: si falla, el diálogo sigue con las demás.
        var valores = await CargarFuenteAsync(
            () => _proveedorService.ListarValoresDeClasificacionAsync(proveedor.IdProveedor),
            "valores de clasificación del proveedor");
        var rubros = await CargarFuenteAsync(() => _rubroService.ListarAsync(null), "rubros del comercio");
        var categorias = await CargarFuenteAsync(() => _categoriaService.ListarAsync(null, null), "categorías del comercio");
        var marcas = await CargarFuenteAsync(() => _marcaService.ListarAsync(null), "marcas del comercio");

        var categoriasDelProveedor = valores.Where(v => v.Tipo == TipoEquivalenciaEnum.Categoria).ToList();

        RubrosSugeridos = Distintos(rubros.Select(r => r.NombreRubro).Concat(categoriasDelProveedor.Select(v => v.Rubro)));
        MarcasSugeridas = Distintos(marcas.Select(m => m.NombreMarca)
            .Concat(valores.Where(v => v.Tipo == TipoEquivalenciaEnum.Marca).Select(v => v.Texto)));

        // Pares (rubro, categoría) de las dos fuentes: con un rubro conocido, el combo ofrece solo sus categorías.
        _categoriasConocidas = categorias
            .Select(c => (c.NombreRubro, c.NombreCategoria.Trim()))
            .Concat(categoriasDelProveedor
                .Where(v => !string.IsNullOrWhiteSpace(v.Texto))
                .Select(v => (v.Rubro, v.Texto!.Trim())))
            .ToList();
        ActualizarCategoriasSugeridas();
    }

    /// <summary>
    /// Consulta una fuente de sugerencias. Si falla, devuelve una lista vacía y deja el error en el log: sin sugerencias
    /// el ítem se carga igual, escribiendo los textos a mano.
    /// </summary>
    private async Task<IReadOnlyList<T>> CargarFuenteAsync<T>(Func<Task<IReadOnlyList<T>>> consultar, string fuente)
    {
        try
        {
            return await consultar();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudieron cargar los {Fuente} para el alta manual del proveedor {IdProveedor}.", fuente, _proveedor?.IdProveedor);
            return [];
        }
    }

    partial void OnRubroChanged(string value)
    {
        ActualizarCategoriasSugeridas();
    }

    private bool PuedeGuardar()
    {
        return !EstaGuardando
            && !string.IsNullOrWhiteSpace(Codigo)
            && !string.IsNullOrWhiteSpace(Descripcion)
            && Costo is > 0m;
    }

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync(Window? window)
    {
        if (_proveedor is null || Costo is not { } costo)
        {
            return;
        }

        EstaGuardando = true;
        MensajeError = null;

        try
        {
            var dto = new CrearItemCatalogoDto
            {
                IdProveedor = _proveedor.IdProveedor,
                CodigoProveedor = Codigo.Trim(),
                Descripcion = Descripcion.Trim(),
                CostoReposicion = costo,
                CodigoBarras = NuloSiVacio(CodigoBarras),
                RubroProveedor = NuloSiVacio(Rubro),
                CategoriaProveedor = NuloSiVacio(Categoria),
                MarcaProveedor = NuloSiVacio(Marca)
            };

            ItemCreado = await _proveedorService.CrearItemCatalogoAsync(dto);
            DialogResult = true;

            if (window is not null)
            {
                window.DialogResult = true;
                window.Close();
            }
        }
        catch (ValidationException vex)
        {
            MensajeError = string.Join("\n", vex.Errors.Select(e => e.ErrorMessage));
        }
        catch (DomainException dex)
        {
            MensajeError = dex.Message;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error inesperado al dar de alta un ítem en el catálogo del proveedor {IdProveedor}.", _proveedor.IdProveedor);
            MensajeError = "No se pudo guardar el ítem. Intente nuevamente.";
        }
        finally
        {
            EstaGuardando = false;
        }
    }

    [RelayCommand]
    private void Cancelar(Window? window)
    {
        DialogResult = false;

        if (window is not null)
        {
            window.DialogResult = false;
            window.Close();
        }
    }

    /// <summary>
    /// Con un rubro escrito que coincide (sin distinguir mayúsculas) con uno conocido, ofrece solo las categorías de ese
    /// rubro; en cualquier otro caso, todas.
    /// </summary>
    private void ActualizarCategoriasSugeridas()
    {
        var rubro = Rubro.Trim();
        bool rubroConocido = RubrosSugeridos.Any(r => string.Equals(r, rubro, StringComparison.OrdinalIgnoreCase));

        var candidatas = rubroConocido
            ? _categoriasConocidas.Where(c => string.Equals(c.Rubro?.Trim(), rubro, StringComparison.OrdinalIgnoreCase))
            : _categoriasConocidas;

        var nuevas = Distintos(candidatas.Select(c => c.Categoria));

        // OnRubroChanged corre con cada tecla: la lista solo se reemplaza si cambió.
        if (nuevas.SequenceEqual(CategoriasSugeridas))
        {
            return;
        }

        // Un ComboBox editable que pierde su elemento seleccionado al cambiar la lista puede vaciar su Text y, por el
        // binding, la categoría ya escrita: se restaura después del reemplazo.
        var categoriaEscrita = Categoria;
        CategoriasSugeridas = nuevas;
        if (Categoria != categoriaEscrita)
        {
            Categoria = categoriaEscrita;
        }
    }

    private static List<string> Distintos(IEnumerable<string?> valores)
    {
        return valores
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!.Trim())
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string? NuloSiVacio(string valor)
    {
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }
}
