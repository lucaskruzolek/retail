using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Retail.App.Services;
using Retail.Application.DTOs.Clientes;
using Retail.Application.DTOs.Liquidaciones;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Common;
using Retail.Domain.Enums;
using Retail.Domain.Exceptions;

namespace Retail.App.ViewModels.Clientes;

/// <summary>
/// Diálogo «Liquidar cuenta» (RF-39): cancela las ventas elegidas de un cliente en un solo cobro, con una sola factura, al
/// precio original o al de hoy. La segunda pestaña muestra las liquidaciones anteriores.
/// </summary>
/// <remarks>
/// Los importes de cada venta en ambos modos llegan calculados del servicio; acá solo se suman los elegidos. Al confirmar,
/// el servicio recalcula y rechaza si algo cambió (LQ-12).
/// </remarks>
public partial class LiquidarCuentaViewModel : ObservableObject
{
    private static readonly CultureInfo CulturaArgentina = CultureInfo.GetCultureInfo("es-AR");

    private readonly ILiquidacionService _liquidaciones;
    private readonly IFiscalService _fiscal;
    private readonly ICajaService _caja;
    private readonly IExportadorFacturaPdf _exportador;
    private readonly IVentaDialogService _dialogos;
    private readonly ICurrentUserSession _sesion;
    private readonly ILogger<LiquidarCuentaViewModel> _logger;
    private readonly ClienteDto _cliente;
    private bool _anterioresCargadas;

    public LiquidarCuentaViewModel(
        ILiquidacionService liquidaciones,
        IFiscalService fiscal,
        ICajaService caja,
        IExportadorFacturaPdf exportador,
        IVentaDialogService dialogos,
        ICurrentUserSession sesion,
        ILogger<LiquidarCuentaViewModel> logger,
        ClienteDto cliente)
    {
        _liquidaciones = liquidaciones ?? throw new ArgumentNullException(nameof(liquidaciones));
        _fiscal = fiscal ?? throw new ArgumentNullException(nameof(fiscal));
        _caja = caja ?? throw new ArgumentNullException(nameof(caja));
        _exportador = exportador ?? throw new ArgumentNullException(nameof(exportador));
        _dialogos = dialogos ?? throw new ArgumentNullException(nameof(dialogos));
        _sesion = sesion ?? throw new ArgumentNullException(nameof(sesion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _cliente = cliente ?? throw new ArgumentNullException(nameof(cliente));
    }

    public event EventHandler<bool>? RequestClose;

    /// <summary>Liquidación registrada, disponible cuando el diálogo se cierra confirmando.</summary>
    public LiquidacionDto? Resultado { get; private set; }

    public string Titulo => $"Liquidar cuenta: {_cliente.RazonSocialONombre}";

    public ObservableCollection<VentaPendienteFila> Ventas { get; } = [];

    public ObservableCollection<LiquidacionFila> Anteriores { get; } = [];

    public IReadOnlyList<MedioPagoEnum> MediosPagoDisponibles { get; } =
    [
        MedioPagoEnum.Efectivo,
        MedioPagoEnum.TarjetaDebito,
        MedioPagoEnum.TarjetaCredito,
        MedioPagoEnum.TransferenciaQr
    ];

    // ---------- Estado del diálogo ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VerPendientes), nameof(SinPendientes), nameof(SinAnteriores))]
    private bool _verAnteriores;

    public bool VerPendientes
    {
        get => !VerAnteriores;
        set => VerAnteriores = !value;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SinPendientes), nameof(SinAnteriores))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmarCommand))]
    private bool _estaProcesando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneError))]
    private string? _mensajeError;

    public bool TieneError => !string.IsNullOrEmpty(MensajeError);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneInformacion))]
    private string? _mensajeInformacion;

    public bool TieneInformacion => !string.IsNullOrEmpty(MensajeInformacion);

    public bool SinPendientes => VerPendientes && !EstaProcesando && Ventas.Count == 0;

    public bool SinAnteriores => VerAnteriores && !EstaProcesando && Anteriores.Count == 0;

    // ---------- Elección y totales ----------

    private CuentaPendienteDto? _cuenta;

    private IEnumerable<VentaPendienteFila> Elegidas => Ventas.Where(v => v.Elegida);

    private decimal TotalOriginal => Elegidas.Sum(v => v.Venta.ImporteOriginal);

    private decimal TotalActualizado => Elegidas.Sum(v => v.Venta.ImporteActualizado);

    /// <summary>Precios elegidos, o <c>null</c>: ninguno viene sugerido (LQ-06).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsOriginal), nameof(EsActualizado))]
    private ModoPrecioLiquidacionEnum? _modoElegido;

    public bool EsOriginal
    {
        get => ModoElegido == ModoPrecioLiquidacionEnum.Original;
        set => Elegir(ModoPrecioLiquidacionEnum.Original, value);
    }

    public bool EsActualizado
    {
        get => ModoElegido == ModoPrecioLiquidacionEnum.Actualizado;
        set => Elegir(ModoPrecioLiquidacionEnum.Actualizado, value);
    }

    /// <summary>Con totales iguales no hay nada que elegir: se registra a precio original (LQ-06).</summary>
    public bool HayQueElegirPrecio => TotalOriginal != TotalActualizado;

    public string TotalOriginalTexto => TotalOriginal.ToString("C2", CulturaArgentina);

    public string TotalActualizadoTexto => TotalActualizado.ToString("C2", CulturaArgentina);

    public string DiferenciaTexto
    {
        get
        {
            decimal diferencia = TotalActualizado - TotalOriginal;
            return diferencia switch
            {
                > 0m => $"Actualizar cobra {diferencia.ToString("C2", CulturaArgentina)} más.",
                < 0m => $"Actualizar cobra {(-diferencia).ToString("C2", CulturaArgentina)} menos.",
                _ => "Los precios de hoy dan el mismo total."
            };
        }
    }

    private ModoPrecioLiquidacionEnum? ModoEfectivo => HayQueElegirPrecio ? ModoElegido : ModoPrecioLiquidacionEnum.Original;

    private decimal? Total => ModoEfectivo switch
    {
        ModoPrecioLiquidacionEnum.Original => TotalOriginal,
        ModoPrecioLiquidacionEnum.Actualizado => TotalActualizado,
        _ => null
    };

    private decimal ACuentaAplicado => ReglasLiquidacion.AplicarACuenta(_cuenta?.ACuenta ?? 0m, Total ?? 0m);

    /// <summary>Lo que se cobra ahora, o <c>null</c> si falta elegir los precios.</summary>
    public decimal? ACobrar => Total - ACuentaAplicado;

    public bool TieneACuenta => _cuenta is { ACuenta: > 0m };

    public string ACuentaTexto => $"Ya pagó a cuenta: {(_cuenta?.ACuenta ?? 0m).ToString("C2", CulturaArgentina)}";

    public string ACobrarTexto => ACobrar?.ToString("C2", CulturaArgentina) ?? "Elija los precios";

    public bool HayQueCobrar => ACobrar is > 0m;

    public bool HayArticulosDeBaja => HayQueElegirPrecio && Elegidas.Any(v => v.TieneArticuloDeBaja);

    /// <summary>Selecciona o quita todas las ventas. Nulo: hay algunas elegidas.</summary>
    public bool? TodasElegidas
    {
        get => Ventas.All(v => v.Elegida) ? true : Ventas.Any(v => v.Elegida) ? null : false;
        set
        {
            foreach (var venta in Ventas)
            {
                venta.Elegida = value ?? false;
            }
        }
    }

    // ---------- Cobro ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsEfectivo), nameof(VueltoTexto))]
    private MedioPagoEnum _medioPago = MedioPagoEnum.Efectivo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VueltoTexto))]
    private decimal _efectivoRecibido;

    [ObservableProperty]
    private string? _referencia;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoConfirmar))]
    private bool _facturar;

    [ObservableProperty]
    private bool _imprimir = true;

    public bool EsEfectivo => MedioPago == MedioPagoEnum.Efectivo;

    public string VueltoTexto =>
        (EsEfectivo ? Math.Max(0m, EfectivoRecibido - (ACobrar ?? 0m)) : 0m).ToString("C2", CulturaArgentina);

    /// <summary>Hay facturación activa y al menos una venta que entra en la factura única.</summary>
    public bool PuedeFacturar => _cuenta is { PuedeFacturar: true } && Elegidas.Any(v => !v.Venta.SoloCobro);

    public string TextoConfirmar => (ACobrar == 0m, Facturar && PuedeFacturar) switch
    {
        (true, true) => "Liquidar y facturar",
        (true, false) => "Liquidar",
        (false, true) => "Cobrar y facturar",
        _ => "Cobrar"
    };

    // ---------- Operaciones ----------

    /// <summary>Lee las ventas pendientes. Lo llama el diálogo al abrirse.</summary>
    public Task InicializarAsync()
    {
        return EjecutarAsync("consultar la cuenta", CargarPendientesAsync);
    }

    [RelayCommand(CanExecute = nameof(PuedeConfirmar))]
    private async Task ConfirmarAsync()
    {
        if (ModoEfectivo is not ModoPrecioLiquidacionEnum modo || Total is not decimal total || ACobrar is not decimal aCobrar)
        {
            return;
        }

        if (HayQueCobrar && EsEfectivo && EfectivoRecibido < aCobrar)
        {
            MensajeError = "El efectivo recibido es inferior al importe a cobrar.";
            return;
        }

        await EjecutarAsync("registrar la liquidación", async () =>
        {
            var turno = await Task.Run(() => _caja.ObtenerTurnoActivoAsync());
            if (turno is null || turno.Estado != EstadoTurnoEnum.Abierto)
            {
                MensajeError = "Abra un turno de caja para liquidar la cuenta.";
                return;
            }

            if (_sesion.IdUsuario is not int idUsuario)
            {
                MensajeError = "No se pudo identificar el usuario de la sesión. Vuelva a iniciar sesión.";
                return;
            }

            var dto = new LiquidarCuentaDto
            {
                IdCliente = _cliente.IdCliente,
                IdTurno = turno.IdTurno,
                IdUsuario = idUsuario,
                IdsVentas = Elegidas.Select(v => v.Venta.IdVenta).ToList(),
                ModoPrecio = modo,
                TotalVisto = total,
                ACobrarVisto = aCobrar,
                MedioPago = MedioPago,
                Referencia = string.IsNullOrWhiteSpace(Referencia) ? null : Referencia.Trim(),
                Facturar = Facturar && PuedeFacturar,
                Imprimir = Imprimir
            };

            Resultado = await Task.Run(() => _liquidaciones.LiquidarAsync(dto));
            RequestClose?.Invoke(this, true);
        });
    }

    private bool PuedeConfirmar() => !EstaProcesando && Total is not null && Elegidas.Any();

    [RelayCommand]
    private void Cancelar()
    {
        RequestClose?.Invoke(this, false);
    }

    [RelayCommand]
    private static void AlternarDetalle(VentaPendienteFila? venta)
    {
        if (venta is not null)
        {
            venta.Desplegada = !venta.Desplegada;
        }
    }

    [RelayCommand]
    private Task ReimprimirAsync(LiquidacionFila? fila)
    {
        return fila is null
            ? Task.CompletedTask
            : EjecutarAsync("reimprimir la liquidación", async () =>
            {
                await Task.Run(() => _liquidaciones.ReimprimirAsync(fila.IdLiquidacion));
                MensajeInformacion = $"La liquidación {fila.NumeroTexto} se envió a la impresora.";
            });
    }

    [RelayCommand]
    private Task FacturarAnteriorAsync(LiquidacionFila? fila)
    {
        if (fila is null || !fila.PuedeFacturar || _sesion.IdUsuario is not int idActor)
        {
            return Task.CompletedTask;
        }

        return EjecutarAsync("facturar la liquidación", async () =>
        {
            var comprobante = await Task.Run(() => _fiscal.FacturarLiquidacionAsync(idActor, fila.IdLiquidacion));
            await CargarAnterioresAsync();
            MensajeInformacion = comprobante.Estado == EstadoComprobanteFiscalEnum.Autorizado
                ? $"Se emitió la factura {comprobante.NumeroFormateado}."
                : "La factura quedó pendiente: se resuelve desde la Consola fiscal.";
        });
    }

    [RelayCommand]
    private Task DescargarAsync(LiquidacionFila? fila)
    {
        if (fila is null || !fila.PuedeDescargar || _sesion.IdUsuario is not int idActor)
        {
            return Task.CompletedTask;
        }

        return EjecutarAsync("descargar la factura", async () =>
        {
            var factura = await Task.Run(() => _fiscal.ObtenerFacturaPdfDeLiquidacionAsync(idActor, fila.IdLiquidacion));
            if (_dialogos.ElegirRutaFacturaPdf($"Factura {fila.FacturaTexto}.pdf") is not string ruta)
            {
                return;
            }

            await Task.Run(() => _exportador.ExportarAsync(factura, ruta));
            MensajeInformacion = $"La factura se guardó en {ruta}";
        });
    }

    partial void OnVerAnterioresChanged(bool value)
    {
        MensajeError = null;
        MensajeInformacion = null;
        if (value && !_anterioresCargadas)
        {
            _ = EjecutarAsync("consultar las liquidaciones anteriores", CargarAnterioresAsync);
        }
    }

    private async Task CargarPendientesAsync()
    {
        _cuenta = await Task.Run(() => _liquidaciones.ObtenerPendientesAsync(_cliente.IdCliente));
        Facturar = _cuenta.SugerirFacturar;

        foreach (var anterior in Ventas)
        {
            anterior.PropertyChanged -= AlCambiarUnaVenta;
        }

        Ventas.Clear();
        foreach (var venta in _cuenta.Ventas)
        {
            var fila = new VentaPendienteFila(venta);
            fila.PropertyChanged += AlCambiarUnaVenta;
            Ventas.Add(fila);
        }

        ActualizarTotales();
    }

    private async Task CargarAnterioresAsync()
    {
        var filas = await Task.Run(() => _liquidaciones.ListarAsync(_cliente.IdCliente));
        Anteriores.Clear();
        foreach (var fila in filas)
        {
            Anteriores.Add(new LiquidacionFila(fila, _cuenta is { PuedeFacturar: true }));
        }

        _anterioresCargadas = true;
    }

    private void AlCambiarUnaVenta(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VentaPendienteFila.Elegida))
        {
            ActualizarTotales();
        }
    }

    private void Elegir(ModoPrecioLiquidacionEnum modo, bool elegido)
    {
        // El RadioButton que se desmarca también avisa: solo importa el que se marca.
        if (elegido)
        {
            ModoElegido = modo;
            ActualizarTotales();
        }
    }

    private void ActualizarTotales()
    {
        MensajeError = null;
        EfectivoRecibido = ACobrar ?? 0m;

        // Casi todas las propiedades calculadas dependen de la elección: se avisan juntas.
        OnPropertyChanged(string.Empty);
        ConfirmarCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Una operación por vez: todas usan el mismo DbContext. Los errores se muestran en el diálogo, que sigue abierto.</summary>
    private async Task EjecutarAsync(string operacion, Func<Task> accion)
    {
        if (EstaProcesando)
        {
            return;
        }

        MensajeError = null;
        MensajeInformacion = null;
        EstaProcesando = true;
        try
        {
            await accion();
        }
        catch (ValidationException ex)
        {
            MensajeError = string.Join(Environment.NewLine, ex.Errors.Select(e => e.ErrorMessage));
        }
        catch (Exception ex) when (ex is DomainException or ConflictoDeConcurrenciaException or OperacionNoAutorizadaException)
        {
            MensajeError = ex.Message;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "No se pudo {Operacion}", operacion);
            MensajeError = $"No se pudo {operacion}: {ex.Message}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error al {Operacion}", operacion);
            MensajeError = $"No se pudo {operacion}. Intente de nuevo.";
        }
        finally
        {
            EstaProcesando = false;
        }
    }
}
