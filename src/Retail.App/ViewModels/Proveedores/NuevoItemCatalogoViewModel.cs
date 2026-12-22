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
/// ViewModel del diálogo modal para dar de alta a mano un ítem en el catálogo de un proveedor. No pide rubro ni
/// categoría (M-85): la categoría la sugieren las reglas y se confirma al incorporar. La marca sugiere las del comercio
/// junto con las que ya traen las planillas del proveedor, y el usuario puede tipear una nueva.
/// </summary>
public partial class NuevoItemCatalogoViewModel : ObservableObject
{
    private readonly IProveedorService _proveedorService;
    private readonly IMarcaService _marcaService;
    private readonly ILogger<NuevoItemCatalogoViewModel> _logger;

    private ProveedorDto? _proveedor;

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
    private string _marca = string.Empty;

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
        IMarcaService marcaService,
        ILogger<NuevoItemCatalogoViewModel> logger)
    {
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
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
    /// Fija el proveedor del ítem y carga en segundo plano las marcas para sugerir. Si la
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
        var marcas = await CargarFuenteAsync(() => _marcaService.ListarAsync(null), "marcas del comercio");

        MarcasSugeridas = Distintos(marcas.Select(m => m.NombreMarca)
            .Concat(valores.Where(v => v.Tipo == TipoEquivalenciaEnum.Marca).Select(v => v.Texto)));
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
