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
/// ViewModel del diálogo modal para dar de alta a mano un ítem en el catálogo de un proveedor. Ofrece como sugerencia
/// los rubros, categorías y marcas que ya traen sus planillas, para que el usuario escriba los mismos textos y se
/// apliquen las equivalencias del proveedor (el usuario igual puede tipear un valor nuevo).
/// </summary>
public partial class NuevoItemCatalogoViewModel : ObservableObject
{
    private readonly IProveedorService _proveedorService;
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

    public NuevoItemCatalogoViewModel(IProveedorService proveedorService, ILogger<NuevoItemCatalogoViewModel> logger)
    {
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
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

        try
        {
            var valores = await _proveedorService.ListarValoresDeClasificacionAsync(proveedor.IdProveedor);

            var categorias = valores.Where(v => v.Tipo == TipoEquivalenciaEnum.Categoria).ToList();

            RubrosSugeridos = Distintos(categorias.Select(v => v.Rubro));
            MarcasSugeridas = Distintos(valores.Where(v => v.Tipo == TipoEquivalenciaEnum.Marca).Select(v => v.Texto));
            _categoriasConocidas = categorias
                .Where(v => !string.IsNullOrWhiteSpace(v.Texto))
                .Select(v => (v.Rubro, v.Texto!.Trim()))
                .ToList();
            ActualizarCategoriasSugeridas();
        }
        catch (Exception ex)
        {
            // Las sugerencias son una ayuda: sin ellas se puede cargar el ítem escribiendo los textos a mano. El error
            // no se muestra, pero queda registrado.
            _logger.LogWarning(ex, "No se pudieron cargar las sugerencias de clasificación del proveedor {IdProveedor}.", proveedor.IdProveedor);
            RubrosSugeridos = [];
            MarcasSugeridas = [];
            _categoriasConocidas = [];
            ActualizarCategoriasSugeridas();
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
