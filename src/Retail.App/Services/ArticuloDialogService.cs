using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Retail.App.ViewModels.Articulos;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Articulos;
using Retail.Application.DTOs.Proveedores;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Enums;

namespace Retail.App.Services;

/// <summary>
/// Implementación de los servicios de diálogo modal para el módulo de catálogo de artículos.
/// </summary>
public class ArticuloDialogService : IArticuloDialogService
{
    private readonly IServiceProvider? _serviceProvider;
    private readonly ILogger<ArticuloDialogService> _logger;
    private readonly IAvisoFlotanteService _avisos;

    public ArticuloDialogService(
        IServiceProvider? serviceProvider = null,
        ILogger<ArticuloDialogService>? logger = null,
        IAvisoFlotanteService? avisos = null)
    {
        _serviceProvider = serviceProvider;
        _logger = logger ?? NullLogger<ArticuloDialogService>.Instance;
        _avisos = avisos ?? new AvisoFlotanteService();
    }

    public bool Confirmar(string titulo, string mensaje)
    {
        var result = MessageBox.Show(
            mensaje,
            titulo,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        return result == MessageBoxResult.Yes;
    }

    public void MostrarError(string titulo, string mensaje)
    {
        _logger.LogError("Diálogo de error en catálogo. Título: {Titulo}, Mensaje: {Mensaje}", titulo, mensaje);

        MessageBox.Show(
            mensaje,
            titulo,
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    public void MostrarAviso(string mensaje, TipoAvisoFlotanteEnum tipo, TimeSpan? duracion = null)
    {
        _avisos.Mostrar(mensaje, tipo, duracion);
    }

    public void MostrarInformacion(string titulo, string mensaje)
    {
        MessageBox.Show(
            mensaje,
            titulo,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    public CrearArticuloDto? MostrarDialogoCrear(
        IReadOnlyList<CategoriaDto> categorias,
        IReadOnlyList<MarcaDto> marcas,
        Func<CrearArticuloDto, Task>? onGuardarAsync = null,
        RedondeoPrecioEnum redondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano,
        decimal porcentajeGananciaPredeterminado = ConfiguracionComercial.PorcentajeGananciaPredeterminadoDeFabrica)
    {
        var vm = new ArticuloFormViewModel { RedondeoPrecio = redondeoPrecio };
        vm.ConfigurarAlta(categorias, marcas, porcentajeGananciaPredeterminado);
        return MostrarAlta(vm, onGuardarAsync) ? vm.ObtenerCrearDto() : null;
    }

    public bool MostrarDialogoCrearPrecargado(SolicitudAltaArticulo solicitud, Func<CrearArticuloDto, Task> onGuardarAsync)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var vm = new ArticuloFormViewModel { RedondeoPrecio = solicitud.RedondeoPrecio };
        vm.ConfigurarAlta(solicitud.Categorias, solicitud.Marcas, solicitud.PorcentajeGananciaPredeterminado);
        vm.Descripcion = solicitud.Descripcion ?? string.Empty;
        vm.CodigoBarras = solicitud.CodigoBarras;
        vm.AvisoStockInicial = solicitud.AvisoStockInicial;
        if (solicitud.ItemCatalogo is not null)
        {
            vm.AgregarFuente(solicitud.ItemCatalogo);
        }

        return MostrarAlta(vm, onGuardarAsync);
    }

    private bool MostrarAlta(ArticuloFormViewModel vm, Func<CrearArticuloDto, Task>? onGuardarAsync)
    {
        vm.OnAbrirSelectorProveedorAsync = async (texto, idsEnFormulario) =>
        {
            return await AbrirSelectorCatalogoProveedorAsync(
                new ContextoSelectorFuente(vm.IdArticulo, vm.Descripcion, vm.CodigoBarras, idsEnFormulario),
                texto);
        };

        if (onGuardarAsync != null)
        {
            vm.OnGuardarAsync = async () =>
            {
                await onGuardarAsync(vm.ObtenerCrearDto());
            };
        }

        var dialog = new ArticuloFormDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        return dialog.ShowDialog() == true;
    }

    public ActualizarArticuloDto? MostrarDialogoModificar(
        ArticuloDto articulo,
        IReadOnlyList<FuenteArticuloDto> fuentes,
        IReadOnlyList<CategoriaDto> categorias,
        IReadOnlyList<MarcaDto> marcas,
        Func<ActualizarArticuloDto, Task>? onGuardarAsync = null,
        RedondeoPrecioEnum redondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano)
    {
        ArgumentNullException.ThrowIfNull(articulo);

        var vm = new ArticuloFormViewModel { RedondeoPrecio = redondeoPrecio };
        vm.ConfigurarEdicion(articulo, fuentes, categorias, marcas);
        vm.OnAbrirSelectorProveedorAsync = async (texto, idsEnFormulario) =>
        {
            return await AbrirSelectorCatalogoProveedorAsync(
                new ContextoSelectorFuente(vm.IdArticulo, vm.Descripcion, vm.CodigoBarras, idsEnFormulario),
                texto);
        };

        if (onGuardarAsync != null)
        {
            vm.OnGuardarAsync = async () =>
            {
                await onGuardarAsync(vm.ObtenerActualizarDto());
                await AplicarCambioDeIvaAsync(vm);
            };
        }

        var dialog = new ArticuloFormDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        var result = dialog.ShowDialog();
        return result == true ? vm.ObtenerActualizarDto() : null;
    }

    /// <summary>
    /// Segundo paso del guardado en edición (FE-06): <c>ActualizarArticuloDto</c> no lleva el IVA a propósito, así que
    /// si el usuario lo cambió se llama a <c>CambiarTratamientoIvaAsync</c> después de actualizar. Se hace en este orden
    /// porque lo habitual es que falle la actualización (validaciones): así no se toca el IVA de un artículo cuyos
    /// demás datos no se guardaron. Si falla el IVA, los datos ya quedaron guardados: el mensaje lo dice, el diálogo
    /// sigue abierto con lo escrito y reintentar es seguro (la actualización es idempotente).
    /// </summary>
    private async Task AplicarCambioDeIvaAsync(ArticuloFormViewModel vm)
    {
        if (vm.TratamientoIvaACambiar is not { } tratamiento || _serviceProvider == null)
        {
            return;
        }

        try
        {
            var inventario = _serviceProvider.GetRequiredService<IInventarioService>();
            await inventario.CambiarTratamientoIvaAsync(vm.IdArticulo, tratamiento);
            vm.ConfirmarTratamientoIvaAplicado();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo cambiar el IVA del artículo {IdArticulo}", vm.IdArticulo);
            throw new InvalidOperationException(
                $"Los datos se guardaron, pero no se pudo cambiar el IVA: {ex.Message}",
                ex);
        }
    }

    public CrearPresentacionDto? MostrarDialogoCrearPresentacion(
        ArticuloDto origen,
        Func<CrearPresentacionDto, Task>? onGuardarAsync = null,
        RedondeoPrecioEnum redondeoPrecio = RedondeoPrecioEnum.EnteroMasCercano)
    {
        ArgumentNullException.ThrowIfNull(origen);

        var vm = new PresentacionFormViewModel { RedondeoPrecio = redondeoPrecio };
        vm.Configurar(origen);

        if (onGuardarAsync != null)
        {
            vm.OnGuardarAsync = async () =>
            {
                await onGuardarAsync(vm.ObtenerDto());
            };
        }

        var dialog = new PresentacionFormDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        var result = dialog.ShowDialog();
        return result == true ? vm.ObtenerDto() : null;
    }

    public int? MostrarDialogoCambiarCategoria(
        string titulo,
        string cantidadArticulos,
        IReadOnlyList<RubroDto> rubros,
        IReadOnlyList<CategoriaDto> categorias,
        int? idRubroInicial)
    {
        var vm = new CambiarCategoriaViewModel(titulo, cantidadArticulos, rubros, categorias, idRubroInicial);
        var dialog = new CambiarCategoriaDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        dialog.ShowDialog();
        return vm.IdCategoriaElegida;
    }

    public int? MostrarDialogoFraccionar(
        ArticuloDto derivado,
        ArticuloDto origen,
        Func<FraccionarDto, Task<int>>? onConfirmarAsync = null)
    {
        ArgumentNullException.ThrowIfNull(derivado);
        ArgumentNullException.ThrowIfNull(origen);

        var vm = new FraccionarViewModel();
        vm.Configurar(derivado, origen);

        if (onConfirmarAsync != null)
        {
            vm.OnConfirmarAsync = () => onConfirmarAsync(vm.ObtenerDto());
        }

        var dialog = new FraccionarDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        var result = dialog.ShowDialog();
        return result == true ? vm.UnidadesObtenidas ?? vm.UnidadesResultantes : null;
    }

    public async Task<CatalogoProveedorDto?> AbrirSelectorCatalogoProveedorAsync(
        ContextoSelectorFuente contexto,
        string? textoInicial = null,
        int? idProveedor = null)
    {
        if (_serviceProvider == null)
        {
            return null;
        }

        var vm = _serviceProvider.GetRequiredService<SeleccionarCatalogoProveedorModalViewModel>();
        await vm.InicializarAsync(contexto, textoInicial, idProveedor);

        var dialog = new SeleccionarCatalogoProveedorModalDialog(vm);
        if (System.Windows.Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }

        var result = dialog.ShowDialog();
        return result == true && vm.DialogResult ? vm.ItemSeleccionado : null;
    }
}

