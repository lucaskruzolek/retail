using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Retail.App.Helpers;
using Retail.App.Services;
using Retail.App.ViewModels.Comun;
using Retail.App.ViewModels.Reportes;
using Retail.Application.DTOs.Gastos;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Gastos;

/// <summary>
/// Lista de gastos del negocio (G-1 a G-9): el Gerente elige un período y, si quiere, una categoría; ve los gastos y su
/// suma, y puede registrar, corregir y anular. Toda consulta pasa por <see cref="IGastoService"/> en segundo plano
/// (Ley 4) y por <see cref="CargaSerializada"/> porque comparte el DbContext de la pantalla.
/// </summary>
public partial class GastosViewModel : ObservableObject, IDisposable
{
    private readonly CargaSerializada _carga = new();
    private readonly IGastoService _gastoService;
    private readonly IGastoDialogService _dialogService;
    private readonly ICurrentUserSession _sesion;
    private readonly ILogger<GastosViewModel> _logger;

    public GastosViewModel(
        IGastoService gastoService,
        IGastoDialogService dialogService,
        ICurrentUserSession sesion,
        TimeProvider reloj,
        ILogger<GastosViewModel> logger)
    {
        _gastoService = gastoService ?? throw new ArgumentNullException(nameof(gastoService));
        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ArgumentNullException.ThrowIfNull(reloj);

        // El período exige los dos extremos y no admite fechas futuras (un gasto no puede tener fecha futura).
        var hoy = TimeZoneInfo.ConvertTime(reloj.GetUtcNow(), TimeZoneInfo.Local).Date;
        FiltroPeriodo = new FiltroFechaColumnaViewModel("Período", reloj, exigeRangoCompleto: true)
        {
            FechaMaxima = hoy
        };
        FiltroPeriodo.EstablecerRango(new DateTime(hoy.Year, hoy.Month, 1), hoy);
        FiltroPeriodo.Aplicado += (_, _) => _ = CargarCommand.ExecuteAsync(null);

        _categoriaFiltro = TextosGasto.OpcionesParaFiltro[0];
    }

    public ObservableCollection<GastoFila> Gastos { get; } = new();

    public FiltroFechaColumnaViewModel FiltroPeriodo { get; }

    public IReadOnlyList<OpcionCategoriaGasto> Categorias { get; } = TextosGasto.OpcionesParaFiltro;

    [ObservableProperty]
    private OpcionCategoriaGasto _categoriaFiltro;

    [ObservableProperty]
    private GastoFila? _gastoSeleccionado;

    /// <summary>Suma de los gastos que muestra la lista (calculada en SQL).</summary>
    [ObservableProperty]
    private string _totalTexto = FormatoReporte.Moneda(0m);

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeEstado))]
    private string? _mensajeEstado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneMensajeError))]
    private string? _mensajeError;

    public bool TieneMensajeEstado => !string.IsNullOrWhiteSpace(MensajeEstado);

    public bool TieneMensajeError => !string.IsNullOrWhiteSpace(MensajeError);

    /// <summary>Sin gastos en el período: la grilla muestra un texto de lista vacía.</summary>
    public bool EstaVacia => Gastos.Count == 0;

    partial void OnCategoriaFiltroChanged(OpcionCategoriaGasto value)
    {
        _ = CargarCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private async Task CargarAsync(CancellationToken cancellationToken = default)
    {
        if (_sesion.IdUsuario is not { } idActor
            || FiltroPeriodo.DesdeAplicado is not { } desde
            || FiltroPeriodo.HastaAplicado is not { } hasta)
        {
            return;
        }

        var filtro = new FiltroGastosDto
        {
            Desde = DateOnly.FromDateTime(desde),
            Hasta = DateOnly.FromDateTime(hasta),
            Categoria = CategoriaFiltro.Valor
        };

        IsBusy = true;
        MensajeError = null;

        await _carga.EjecutarAsync(
            token => Task.Run(() => _gastoService.ListarAsync(idActor, filtro, token), token),
            listado =>
            {
                Gastos.Clear();
                foreach (var gasto in listado.Filas)
                {
                    Gastos.Add(new GastoFila(gasto));
                }

                TotalTexto = FormatoReporte.Moneda(listado.Total);
                OnPropertyChanged(nameof(EstaVacia));
            },
            ex =>
            {
                _logger.LogError(ex, "Error al cargar los gastos");
                // OperacionNoAutorizadaException es una DomainException: su mensaje ya está pensado para el operador.
                MensajeError = ex is DomainException
                    ? ex.Message
                    : "No se pudo cargar la lista de gastos.";
            },
            cancellationToken: cancellationToken);

        IsBusy = _carga.EnCurso;
    }

    [RelayCommand]
    private async Task NuevoAsync()
    {
        if (await _dialogService.AbrirFormularioNuevoAsync())
        {
            await CargarAsync();
            MensajeEstado = "Gasto registrado.";
        }
    }

    [RelayCommand]
    private async Task EditarAsync(GastoFila? fila = null)
    {
        var objetivo = fila ?? GastoSeleccionado;
        if (objetivo is null)
        {
            MensajeError = "Seleccione un gasto de la grilla para corregir [F4].";
            return;
        }

        if (await _dialogService.AbrirFormularioEditarAsync(objetivo.Datos))
        {
            await CargarAsync();
            MensajeEstado = "Gasto corregido.";
        }
    }

    [RelayCommand]
    private async Task AnularAsync(GastoFila? fila = null)
    {
        var objetivo = fila ?? GastoSeleccionado;
        if (objetivo is null)
        {
            MensajeError = "Seleccione un gasto de la grilla para anular.";
            return;
        }

        if (_sesion.IdUsuario is not { } idActor)
        {
            return;
        }

        if (!await _dialogService.ConfirmarAnulacionAsync(objetivo.Descripcion))
        {
            return;
        }

        try
        {
            await _gastoService.AnularAsync(idActor, objetivo.IdGasto);
            GastoSeleccionado = null;
            await CargarAsync();
            MensajeEstado = "Gasto anulado.";
        }
        catch (DomainException ex)
        {
            MensajeError = ex.Message;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al anular el gasto {IdGasto}", objetivo.IdGasto);
            MensajeError = "Error al anular el gasto.";
        }
    }

    /// <summary>Lo invoca el scope de la pantalla al salir de ella: cancela la carga en curso (H-19).</summary>
    public void Dispose()
    {
        _carga.Dispose();
        GC.SuppressFinalize(this);
    }
}
