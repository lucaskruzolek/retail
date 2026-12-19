using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Retail.App.Services;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Gastos;

/// <summary>Opción del combo de proveedor del formulario; <see cref="IdProveedor"/> en <c>null</c> es "Sin proveedor" (G-5).</summary>
public sealed record OpcionProveedorGasto(int? IdProveedor, string Texto);

/// <summary>
/// Formulario modal de alta y corrección de un gasto (G-1 a G-5). El formulario no decide las reglas: arma
/// <see cref="DatosGastoDto"/> y el servicio las valida; sus mensajes se muestran tal cual.
/// </summary>
public partial class GastoFormViewModel : ObservableObject
{
    public const string SinProveedor = "Sin proveedor";

    private readonly IGastoService _gastoService;
    private readonly IProveedorService _proveedorService;
    private readonly ICurrentUserSession _sesion;

    private int _idGasto;

    public GastoFormViewModel(
        IGastoService gastoService,
        IProveedorService proveedorService,
        ICurrentUserSession sesion)
    {
        _gastoService = gastoService ?? throw new ArgumentNullException(nameof(gastoService));
        _proveedorService = proveedorService ?? throw new ArgumentNullException(nameof(proveedorService));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));

        Proveedores = [new OpcionProveedorGasto(null, SinProveedor)];
        _proveedor = Proveedores[0];
        _categoria = TextosGasto.OpcionesDeCategoria[^1];
    }

    public IReadOnlyList<OpcionCategoriaGasto> Categorias { get; } = TextosGasto.OpcionesDeCategoria;

    public IReadOnlyList<OpcionProveedorGasto> Proveedores { get; private set; }

    [ObservableProperty]
    private DateTime _fechaEmision = DateTime.Today;

    [ObservableProperty]
    private decimal _monto;

    [ObservableProperty]
    private OpcionCategoriaGasto _categoria;

    [ObservableProperty]
    private string _descripcion = string.Empty;

    /// <summary>Un solo binding con valor en ConverterParameter: <c>FACTURA</c> o <c>REMITO</c>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NumeroObligatorio))]
    private string _tipoComprobante = Compra.TipoFactura;

    [ObservableProperty]
    private string _numeroComprobante = string.Empty;

    [ObservableProperty]
    private OpcionProveedorGasto _proveedor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloVentana))]
    private bool _esModoEdicion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    [ObservableProperty]
    private bool _isBusy;

    public bool TieneError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>La factura exige número; el remito no (el dominio lo valida igual).</summary>
    public bool NumeroObligatorio => TipoComprobante == Compra.TipoFactura;

    public string TituloVentana => EsModoEdicion ? "Corregir gasto" : "Nuevo gasto";

    public bool DialogResult { get; private set; }

    /// <summary>Carga los proveedores vigentes del combo; falla en silencio y deja solo "Sin proveedor".</summary>
    public async Task CargarProveedoresAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var lista = await _proveedorService.ListarProveedoresAsync(cancellationToken);
            Proveedores = new[] { new OpcionProveedorGasto(null, SinProveedor) }
                .Concat(lista.OrderBy(p => p.RazonSocial).Select(p => new OpcionProveedorGasto(p.IdProveedor, p.RazonSocial)))
                .ToList();
            OnPropertyChanged(nameof(Proveedores));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            MensajeError = "No se pudo cargar la lista de proveedores; podés guardar el gasto sin proveedor.";
        }
    }

    public void ConfigurarAlta()
    {
        EsModoEdicion = false;
        _idGasto = 0;
        FechaEmision = DateTime.Today;
        Monto = 0m;
        Categoria = Categorias[^1];
        Descripcion = string.Empty;
        TipoComprobante = Compra.TipoFactura;
        NumeroComprobante = string.Empty;
        Proveedor = Proveedores[0];
        MensajeError = null;
    }

    public void ConfigurarEdicion(GastoDto gasto)
    {
        ArgumentNullException.ThrowIfNull(gasto);

        EsModoEdicion = true;
        _idGasto = gasto.IdGasto;
        FechaEmision = gasto.FechaEmision.Date;
        Monto = gasto.Monto;
        Categoria = Categorias.First(c => c.Valor == gasto.Categoria);
        Descripcion = gasto.Descripcion;
        TipoComprobante = gasto.TipoComprobante;
        NumeroComprobante = gasto.NumeroComprobante;
        Proveedor = Proveedores.FirstOrDefault(p => p.IdProveedor == gasto.IdProveedor) ?? Proveedores[0];
        MensajeError = null;
    }

    [RelayCommand]
    private async Task GuardarAsync(Window? window)
    {
        if (_sesion.IdUsuario is not { } idActor || Categoria.Valor is not { } categoria)
        {
            MensajeError = "No hay una sesión activa para registrar el gasto.";
            return;
        }

        IsBusy = true;
        MensajeError = null;

        try
        {
            var datos = new DatosGastoDto
            {
                // El día elegido a medianoche local, igual que las compras: el servicio lo compara como día.
                FechaEmision = FechaEmision.Date.ToUniversalTime(),
                Monto = Monto,
                Categoria = categoria,
                Descripcion = Descripcion,
                TipoComprobante = TipoComprobante,
                NumeroComprobante = NumeroComprobante,
                IdProveedor = Proveedor.IdProveedor
            };

            if (EsModoEdicion)
            {
                await _gastoService.CorregirAsync(idActor, _idGasto, datos);
            }
            else
            {
                await _gastoService.RegistrarAsync(idActor, datos);
            }

            DialogResult = true;
            if (window != null)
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
            MensajeError = $"Error inesperado al guardar: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancelar(Window? window)
    {
        DialogResult = false;
        if (window != null)
        {
            window.DialogResult = false;
            window.Close();
        }
    }
}
