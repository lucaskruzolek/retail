using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Retail.App.ViewModels.Sistema;
using Retail.App.Views.Dialogs;
using Retail.Application.DTOs.Actualizaciones;

namespace Retail.App.Services;

/// <summary>
/// Muestra al usuario el cierre de la aplicación: el normal (la ✕) y el que fuerza una actualización, con su cuenta
/// regresiva, la espera y la reapertura. Las decisiones están en <see cref="VigiaActualizacion"/>,
/// <see cref="CierreOrdenado"/> y <see cref="EsperaActualizacion"/>; acá solo hay ventanas. Se usa en el hilo de la UI.
/// </summary>
public sealed class PresentadorCierre
{
    /// <summary>
    /// Argumento de la copia que se abre al terminar: si la base sigue siendo más nueva, muestra el diagnóstico en lugar de
    /// volver a esperar, para no cerrarse y abrirse sin fin.
    /// </summary>
    public const string ArgumentoTrasActualizar = "--tras-actualizar";

    private static readonly TimeSpan PausaAntesDeAbrir = TimeSpan.FromSeconds(4);

    /// <summary>Si falló hay un motivo que leer, pero Retail igual se abre solo: puede no haber nadie enfrente.</summary>
    private static readonly TimeSpan PausaTrasUnFallo = TimeSpan.FromSeconds(30);

    private readonly CierreOrdenado _cierre;
    private readonly VigiaActualizacion _vigia;
    private readonly EsperaActualizacion _espera;
    private readonly InstanciaUnica _instancia;
    private readonly ProgresoSistemaViewModel _progreso = new();
    private ProgresoSistemaWindow? _ventana;
    private DispatcherTimer? _temporizador;
    private bool _cerrando;
    private bool _reabierta;

    public PresentadorCierre(
        CierreOrdenado cierre,
        VigiaActualizacion vigia,
        EsperaActualizacion espera,
        InstanciaUnica instancia)
    {
        _cierre = cierre ?? throw new ArgumentNullException(nameof(cierre));
        _vigia = vigia ?? throw new ArgumentNullException(nameof(vigia));
        _espera = espera ?? throw new ArgumentNullException(nameof(espera));
        _instancia = instancia ?? throw new ArgumentNullException(nameof(instancia));
    }

    /// <summary>Empieza a vigilar, una vez por segundo, si llegó la hora de una actualización.</summary>
    public void VigilarActualizacion()
    {
        _temporizador = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _temporizador.Tick += AlLatir;
        _temporizador.Start();
    }

    /// <summary>Cierre normal: muestra "Cerrando Retail…" hasta que la sesión quede cerrada y termina el proceso.</summary>
    public async Task CerrarAsync()
    {
        if (!EmpezarCierre())
        {
            return;
        }

        _progreso.Mostrar("Cerrando Retail…", "Guardando y cerrando la sesión.");
        MostrarVentana();

        await _cierre.EjecutarAsync();
        System.Windows.Application.Current.Shutdown();
    }

    /// <summary>
    /// Cierra la sesión y queda esperando la versión nueva. Lo usan la actualización forzada y el arranque, cuando el
    /// servidor está migrando o la base ya es más nueva que esta aplicación.
    /// </summary>
    public async Task CerrarYEsperarActualizacionAsync()
    {
        if (!EmpezarCierre())
        {
            return;
        }

        _progreso.Mostrar("Actualizando Retail…", "Cerrando la sesión.");
        MostrarVentana();

        await _cierre.EjecutarAsync();

        // Sin el mutex, el agente ya puede cambiar la versión aunque este proceso siga vivo mostrando el progreso.
        _instancia.Dispose();

        _progreso.Mostrar("Actualizando Retail…", "Consultando el estado de la actualización.", puedeCerrarse: true);
        var esperando = true;
        var avance = new Progress<ProgresoActualizacionDto>(paso =>
        {
            // Un aviso puede llegar tarde, cuando la ventana ya muestra el resultado.
            if (esperando)
            {
                _progreso.Porcentaje = paso.Porcentaje;
                _progreso.Detalle = $"{paso.Detalle}. Puede minimizar esta ventana, pero no apague la PC.";
            }
        });
        var resultado = await Task.Run(() => _espera.EsperarAsync(avance));
        esperando = false;

        // Una pausa para que el usuario alcance a leer cómo terminó.
        if (resultado.Actualizada)
        {
            _progreso.Mostrar("Retail está actualizado", "Abriendo Retail…", puedeCerrarse: true);
            _progreso.Porcentaje = 100;
            await Task.Delay(PausaAntesDeAbrir);
        }
        else
        {
            _progreso.Mostrar(
                "No se pudo completar la actualización",
                $"{resultado.Motivo} Retail se abre con la versión que ya tenía.",
                trabajando: false,
                textoAccion: "Abrir Retail",
                accion: Reabrir,
                puedeCerrarse: true);
            await Task.Delay(PausaTrasUnFallo);
        }

        Reabrir();
    }

    private bool EmpezarCierre()
    {
        if (_cerrando)
        {
            return false;
        }

        _cerrando = true;
        _temporizador?.Stop();
        return true;
    }

    private async void AlLatir(object? sender, EventArgs e)
    {
        if (_cerrando)
        {
            return;
        }

        var estado = _vigia.Evaluar();
        switch (estado.Accion)
        {
            case AccionVigiaEnum.Cerrar:
                await CerrarYEsperarActualizacionAsync();
                break;

            case AccionVigiaEnum.CuentaRegresiva:
                _progreso.Mostrar(
                    $"Retail se cierra en {Math.Ceiling(estado.Restante.TotalSeconds):0} segundos",
                    "Hay una actualización. Termine lo que está haciendo: lo que no guarde se pierde.",
                    trabajando: false,
                    textoAccion: "Cerrar ahora",
                    accion: () => _ = CerrarYEsperarActualizacionAsync(),
                    siempreVisible: true);
                if (_ventana is null)
                {
                    // Sin quitarle el foco al cajero, que puede estar terminando una venta.
                    CrearVentana().ShowActivated = false;
                    _ventana!.Show();
                }

                break;

            default:
                // La cancelaron durante la cuenta regresiva.
                CerrarVentana();
                break;
        }
    }

    private void MostrarVentana()
    {
        var aplicacion = System.Windows.Application.Current;

        // La aplicación sigue viva sin la ventana principal: el proceso termina recién con Shutdown().
        aplicacion.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var ventana = _ventana ?? CrearVentana();

        // Ocultar un modal también lo termina, así que no queda ninguno trabado detrás.
        foreach (var otra in aplicacion.Windows.OfType<Window>().Where(w => w != ventana && w.IsVisible).ToList())
        {
            otra.Hide();
        }

        ventana.Show();
        ventana.Activate();
    }

    private ProgresoSistemaWindow CrearVentana()
    {
        _ventana = new ProgresoSistemaWindow(_progreso);
        _ventana.Closed += (_, _) =>
        {
            _ventana = null;
            if (_cerrando)
            {
                System.Windows.Application.Current.Shutdown();
            }
        };
        return _ventana;
    }

    private void CerrarVentana()
    {
        if (_ventana is null)
        {
            return;
        }

        _progreso.Mostrar(string.Empty, string.Empty, puedeCerrarse: true);
        _ventana.Close();
    }

    private void Reabrir()
    {
        if (_reabierta)
        {
            return;
        }

        try
        {
            // La ruta pasa por el enlace "actual", así que arranca la versión que haya quedado activa.
            if (Environment.ProcessPath is { } ejecutable)
            {
                Process.Start(new ProcessStartInfo(ejecutable, ArgumentoTrasActualizar) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory });
            }
        }
        catch (Win32Exception)
        {
            _progreso.Mostrar(
                "Retail no se pudo abrir solo",
                "Ábralo con el botón o con su acceso directo.",
                trabajando: false,
                textoAccion: "Abrir Retail",
                accion: Reabrir,
                puedeCerrarse: true);
            return;
        }

        _reabierta = true;
        System.Windows.Application.Current.Shutdown();
    }
}
