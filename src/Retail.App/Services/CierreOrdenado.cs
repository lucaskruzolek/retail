using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.App.Services;

/// <summary>
/// Lo que hay que hacer una sola vez antes de que el proceso termine: cerrar la sesión en la base, detener los servicios de
/// fondo (el sidecar fiscal) y pedir la tarea de actualización, por si había una versión esperando que Retail se cerrara.
/// </summary>
/// <remarks>
/// WPF no espera a un <c>OnExit</c> asíncrono: en el primer <c>await</c> sigue apagándose y el proceso termina con la sesión
/// abierta. Por eso el trabajo vive acá y se espera de verdad: la ventana principal lo hace mostrando el progreso, y
/// <c>App.OnExit</c>, bloqueando con un tope. Todo corre fuera del hilo de la UI para que ese bloqueo no se trabe.
/// </remarks>
public sealed class CierreOrdenado
{
    /// <summary>Tope de cada paso: una red caída o un proceso colgado no impiden salir.</summary>
    public static readonly TimeSpan EsperaPorPaso = TimeSpan.FromSeconds(6);

    /// <summary>Tope de <c>App.OnExit</c>, que espera todos los pasos.</summary>
    public static readonly TimeSpan EsperaTotal = TimeSpan.FromSeconds(13);

    private readonly IServiceProvider _servicios;
    private readonly LatidoSesion _latido;
    private readonly ITareaActualizacion _tarea;
    private readonly ILogger<CierreOrdenado> _logger;
    private readonly object _candado = new();
    private Task? _ejecucion;

    public CierreOrdenado(
        IServiceProvider servicios,
        LatidoSesion latido,
        ITareaActualizacion tarea,
        ILogger<CierreOrdenado> logger)
    {
        _servicios = servicios ?? throw new ArgumentNullException(nameof(servicios));
        _latido = latido ?? throw new ArgumentNullException(nameof(latido));
        _tarea = tarea ?? throw new ArgumentNullException(nameof(tarea));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool Iniciado
    {
        get
        {
            lock (_candado)
            {
                return _ejecucion is not null;
            }
        }
    }

    public bool Terminado
    {
        get
        {
            lock (_candado)
            {
                return _ejecucion is { IsCompleted: true };
            }
        }
    }

    /// <summary>Windows se está apagando: no se pide la tarea, que quedaría cortada a la mitad.</summary>
    public bool OmitirActualizacion { get; set; }

    /// <summary>Ejecuta el cierre. Si ya empezó, devuelve la misma tarea. Nunca lanza.</summary>
    public Task EjecutarAsync()
    {
        lock (_candado)
        {
            return _ejecucion ??= Task.Run(CerrarAsync);
        }
    }

    private async Task CerrarAsync()
    {
        var habiaSesion = _latido.SesionIniciada;

        await IntentarAsync("cerrar la sesión", _latido.FinalizarAsync);

        // IHost no está registrado en las pruebas que construyen el contenedor sin host.
        if (_servicios.GetService<IHost>() is { } host)
        {
            await IntentarAsync("detener los servicios de fondo", () => host.StopAsync());
        }

        if (habiaSesion && !OmitirActualizacion)
        {
            _tarea.Solicitar();
        }
    }

    private async Task IntentarAsync(string paso, Func<Task> accion)
    {
        try
        {
            await accion().WaitAsync(EsperaPorPaso);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Al salir no se pudo {Paso}", paso);
        }
    }
}
