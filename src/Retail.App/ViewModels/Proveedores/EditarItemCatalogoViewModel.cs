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
/// ViewModel del diálogo modal para corregir un ítem del catálogo de un proveedor (RF-05). El código se muestra pero no
/// se edita: es la clave con que la próxima planilla vuelve a encontrar el ítem.
/// </summary>
public partial class EditarItemCatalogoViewModel : ObservableObject
{
    private readonly IEdicionItemCatalogoService _edicionService;
    private readonly IProveedorService _proveedorService;
    private readonly IMarcaService _marcaService;
    private readonly ILogger<EditarItemCatalogoViewModel> _logger;

    private CatalogoProveedorDto? _item;

    [ObservableProperty]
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

    public EditarItemCatalogoViewModel(
        IEdicionItemCatalogoService edicionService,
        IProveedorService proveedorService,
        IMarcaService marcaService,
        ILogger<EditarItemCatalogoViewModel> logger)
    {
        _edicionService = edicionService ?? throw new ArgumentNullException(nameof(edicionService));
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
        _marcaService = marcaService ?? throw new ArgumentNullException(nameof(marcaService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string TituloVentana => $"Editar ítem — {_item?.ProveedorRazonSocial}";

    /// <summary>Consecuencias de guardar que el usuario tiene que conocer; vacío si no hay ninguna.</summary>
    public string Aviso
    {
        get
        {
            if (_item is null)
            {
                return string.Empty;
            }

            var avisos = new List<string>();
            if (!_item.EsCargaManual)
            {
                avisos.Add("La próxima planilla que traiga este código reemplazará estos datos.");
            }

            if (_item.EstaVinculado)
            {
                avisos.Add($"Si es la fuente principal de «{_item.NombreArticuloTienda}», un costo nuevo recalcula su precio de venta.");
            }

            return string.Join(" ", avisos);
        }
    }

    public bool TieneAviso => Aviso.Length > 0;

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>Verdadero si el usuario guardó los cambios.</summary>
    public bool DialogResult { get; private set; }

    /// <summary>
    /// Carga los datos del ítem y, en segundo plano, las marcas para sugerir. Los campos quedan completos antes del
    /// primer <c>await</c>; si las sugerencias fallan, el diálogo sigue siendo usable.
    /// </summary>
    public async Task InicializarAsync(CatalogoProveedorDto item)
    {
        ArgumentNullException.ThrowIfNull(item);

        _item = item;
        Codigo = item.CodigoProveedor;
        Descripcion = item.DescripcionProveedor;
        Costo = item.CostoReposicion;
        CodigoBarras = item.CodigoBarras ?? string.Empty;
        Marca = item.MarcaProveedor ?? string.Empty;
        OnPropertyChanged(nameof(TituloVentana));
        OnPropertyChanged(nameof(Aviso));
        OnPropertyChanged(nameof(TieneAviso));

        try
        {
            // Una consulta por vez: comparten el DbContext.
            var marcas = await _marcaService.ListarAsync(null);
            var valores = await _proveedorService.ListarValoresDeClasificacionAsync(item.IdProveedor);
            var marcaEscrita = Marca;
            MarcasSugeridas = marcas.Select(m => m.NombreMarca)
                .Concat(valores.Where(v => v.Tipo == TipoEquivalenciaEnum.Marca).Select(v => v.Texto ?? string.Empty))
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v.Trim())
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(v => v, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            // Un ComboBox editable puede vaciar su texto al cambiar la lista.
            Marca = marcaEscrita;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudieron cargar las marcas sugeridas del ítem {Id}.", item.Id);
        }
    }

    private bool PuedeGuardar()
    {
        return !EstaGuardando && !string.IsNullOrWhiteSpace(Descripcion) && Costo is > 0m;
    }

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync(Window? window)
    {
        if (_item is null || Costo is not { } costo)
        {
            return;
        }

        EstaGuardando = true;
        MensajeError = null;

        try
        {
            await _edicionService.ActualizarAsync(new ActualizarItemCatalogoDto
            {
                IdCatalogoProveedor = _item.Id,
                Descripcion = Descripcion.Trim(),
                CostoReposicion = costo,
                CodigoBarras = NuloSiVacio(CodigoBarras),
                MarcaProveedor = NuloSiVacio(Marca)
            });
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
            _logger.LogError(ex, "Error inesperado al editar el ítem {Id} del catálogo.", _item.Id);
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

    private static string? NuloSiVacio(string valor)
    {
        return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
    }
}
