using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Arranca el sidecar fiscal junto con la aplicación y lo detiene al salir (FE-24).
/// <list type="bullet">
/// <item>Con <see cref="ArcaOptions.UseMockArca"/> no hace nada.</item>
/// <item>Si <c>/health</c> ya responde (otro proceso lo lanzó) lo usa y <b>no lo detiene</b>: solo se mata lo que se lanzó.</item>
/// <item>Si no responde y están <c>node.exe</c> y el sidecar compilado, los lanza ocultos y espera el <c>/health</c>.</item>
/// </list>
/// Después del arranque lo <b>supervisa</b> (FE-38 a FE-42): consulta <c>/health</c> periódicamente y, si no responde,
/// descarta el proceso propio (o toma uno propio si el existente era un huérfano) y lanza otro, con espera creciente
/// si el relanzamiento falla.
/// Nunca impide el arranque de la aplicación: cualquier falla se registra y el sistema sigue en contingencia (RF-17).
/// </summary>
internal sealed partial class ProcesoSidecarHostedService : IHostedService, IDisposable
{
    private static readonly TimeSpan IntervaloSondeoPorDefecto = TimeSpan.FromMilliseconds(500);

    private readonly IArcaClient _arca;
    private readonly ArcaOptions _options;
    private readonly ILanzadorSidecar _lanzador;
    private readonly ILogger<ProcesoSidecarHostedService> _logger;
    private readonly string _directorioBase;
    private readonly TimeSpan _intervaloSondeo;
    private readonly TimeSpan _intervaloSupervision;
    private readonly TimeSpan _esperaBaseRelanzamiento;
    private readonly SenalSupervisionSidecar _senal;
    private readonly CancellationTokenSource _cancelacion = new();

    private Task _arranque = Task.CompletedTask;
    private Task _supervision = Task.CompletedTask;
    private IProcesoSidecar? _proceso;

    public ProcesoSidecarHostedService(
        IArcaClient arca,
        IOptions<ArcaOptions> options,
        ILanzadorSidecar lanzador,
        ILogger<ProcesoSidecarHostedService> logger,
        string? directorioBase = null,
        TimeSpan? intervaloSondeo = null,
        TimeSpan? intervaloSupervision = null,
        TimeSpan? esperaBaseRelanzamiento = null,
        SenalSupervisionSidecar? senal = null)
    {
        _arca = arca;
        _options = options.Value;
        _lanzador = lanzador;
        _logger = logger;
        _directorioBase = directorioBase ?? AppContext.BaseDirectory;
        _intervaloSondeo = intervaloSondeo ?? IntervaloSondeoPorDefecto;
        _intervaloSupervision = intervaloSupervision ?? TimeSpan.FromSeconds(Math.Max(1, _options.IntervaloSupervisionSegundos));
        _esperaBaseRelanzamiento = esperaBaseRelanzamiento ?? _intervaloSupervision;
        _senal = senal ?? new SenalSupervisionSidecar();
    }

    /// <summary>Tarea del arranque en segundo plano; las pruebas la esperan.</summary>
    internal Task Arranque => _arranque;

    /// <summary>Tarea del bucle de supervisión; las pruebas comprueban que termina al detener.</summary>
    internal Task Supervision => _supervision;

    /// <summary>
    /// No espera al sidecar: el arranque de Node.js y la espera del <c>/health</c> pueden tardar segundos y no deben
    /// demorar la ventana principal. Si una venta se emite antes de que el sidecar esté listo, queda en contingencia y
    /// se reintenta desde la consola fiscal (RF-17).
    /// </summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var token = _cancelacion.Token;
        _arranque = Task.Run(() => ArrancarSinFallarAsync(token), CancellationToken.None);
        _supervision = Task.Run(() => SupervisarSinFallarAsync(_arranque, token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _cancelacion.CancelAsync();

        try
        {
            await Task.WhenAll(_arranque, _supervision).WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // La aplicación ya no puede esperar más: se detiene lo que haya lanzado igualmente.
        }

        DetenerProceso();
    }

    public void Dispose()
    {
        _cancelacion.Dispose();
        _senal.Dispose();
    }

    private async Task ArrancarSinFallarAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ArrancarAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cierre de la aplicación durante el arranque.
        }
        catch (Exception ex)
        {
            LogArranqueFallido(ex);
        }
    }

    private async Task ArrancarAsync(CancellationToken cancellationToken)
    {
        if (_options.UseMockArca)
        {
            LogEmuladorActivo();
            return;
        }

        var rutaNode = ResolverRuta(_options.RutaNode);
        var rutaSidecar = ResolverRuta(_options.RutaSidecar);

        var decision = DecisionArranqueSidecar.Evaluar(
            usaEmulador: false,
            sidecarResponde: await _arca.VerificarSaludAsync(cancellationToken),
            existeNode: rutaNode is not null && File.Exists(rutaNode),
            existeSidecar: rutaSidecar is not null && File.Exists(rutaSidecar));

        switch (decision.Accion)
        {
            case AccionArranqueSidecar.NoHacerNada:
                LogSidecarYaActivo();
                return;
            case AccionArranqueSidecar.NoSePuedeLanzar:
                LogNoSePuedeLanzar(decision.Motivo ?? string.Empty);
                return;
        }

        await LanzarYEsperarAsync(rutaNode!, rutaSidecar!, cancellationToken);
    }

    private async Task SupervisarSinFallarAsync(Task arranque, CancellationToken cancellationToken)
    {
        try
        {
            await arranque;
            if (_options.UseMockArca)
            {
                return;
            }

            await SupervisarAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cierre de la aplicación.
        }
        catch (Exception ex)
        {
            LogSupervisionFallida(ex);
        }
    }

    /// <summary>
    /// Bucle de supervisión (FE-38): espera el intervalo o el aviso de <see cref="ArcaClient"/> (FE-42), consulta
    /// <c>/health</c> y aplica <see cref="DecisionSupervisionSidecar"/>. Cada vuelta atrapa sus propias excepciones:
    /// un error aislado no mata la supervisión.
    /// </summary>
    private async Task SupervisarAsync(CancellationToken cancellationToken)
    {
        var rutaNode = ResolverRuta(_options.RutaNode);
        var rutaSidecar = ResolverRuta(_options.RutaSidecar);
        var fallos = 0;
        var relanzamientosFallidos = 0;
        var motivoInformado = false;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                bool avisado;
                if (relanzamientosFallidos > 0)
                {
                    // FE-40: tras un relanzamiento fallido no se atiende ningún aviso hasta cumplir la espera.
                    var espera = DecisionSupervisionSidecar.EsperaTrasRelanzamientosFallidos(relanzamientosFallidos, _esperaBaseRelanzamiento);
                    LogRelanzamientoFallido((int)espera.TotalSeconds);
                    await Task.Delay(espera, cancellationToken);
                    _senal.Descartar();
                    avisado = false;
                }
                else
                {
                    avisado = await _senal.EsperarAsync(_intervaloSupervision, cancellationToken);
                }

                if (await _arca.VerificarSaludAsync(cancellationToken))
                {
                    fallos = 0;
                    relanzamientosFallidos = 0;
                    motivoInformado = false;
                    continue;
                }

                // Si avisó ArcaClient, su falla de transporte ya es el primer fallo: este chequeo es el segundo.
                fallos = avisado
                    ? Math.Max(fallos + 1, DecisionSupervisionSidecar.UmbralDeFallos)
                    : fallos + 1;

                var proceso = _proceso;
                var decision = DecisionSupervisionSidecar.Evaluar(
                    respondioUltimoChequeo: false,
                    fallosConsecutivos: fallos,
                    procesoPropioTerminado: proceso is { HaTerminado: true },
                    existeNode: rutaNode is not null && File.Exists(rutaNode),
                    existeSidecar: rutaSidecar is not null && File.Exists(rutaSidecar));

                switch (decision.Accion)
                {
                    case AccionSupervisionSidecar.NoSePuedeRelanzar:
                        if (!motivoInformado)
                        {
                            LogNoSePuedeLanzar(decision.Motivo ?? string.Empty);
                            motivoInformado = true;
                        }

                        break;
                    case AccionSupervisionSidecar.Relanzar:
                        if (proceso is null)
                        {
                            LogAdoptadoCaido(fallos);
                        }
                        else
                        {
                            LogSidecarNoResponde(fallos);
                        }

                        DetenerProceso();
                        var listo = false;
                        try
                        {
                            listo = await LanzarYEsperarAsync(rutaNode!, rutaSidecar!, cancellationToken);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            // Un lanzamiento que ni siquiera inicia cuenta como relanzamiento fallido (espera creciente).
                            LogSupervisionFallida(ex);
                        }

                        fallos = 0;
                        motivoInformado = false;
                        if (listo)
                        {
                            relanzamientosFallidos = 0;
                            LogSidecarRelanzado();
                        }
                        else
                        {
                            relanzamientosFallidos++;
                        }

                        break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                LogSupervisionFallida(ex);
            }
        }
    }

    /// <returns>Verdadero si el proceso lanzado llegó a responder en <c>/health</c> dentro de la espera de arranque.</returns>
    private async Task<bool> LanzarYEsperarAsync(string rutaNode, string rutaSidecar, CancellationToken cancellationToken)
    {
        var puerto = ObtenerPuerto();
        var proceso = _lanzador.Iniciar(
            rutaNode,
            rutaSidecar,
            puerto,
            linea => LogSalidaSidecar(linea),
            linea => LogErrorSidecar(linea));
        _proceso = proceso;
        LogSidecarLanzado(rutaSidecar, puerto);

        var limite = DateTime.UtcNow.AddSeconds(_options.EsperaArranqueSegundos);
        while (DateTime.UtcNow < limite)
        {
            if (proceso.HaTerminado)
            {
                LogSidecarTerminoAntesDeTiempo(proceso.CodigoSalida ?? -1);
                return false;
            }

            if (await _arca.VerificarSaludAsync(cancellationToken))
            {
                LogSidecarListo();
                return true;
            }

            await Task.Delay(_intervaloSondeo, cancellationToken);
        }

        LogSidecarNoRespondio(_options.EsperaArranqueSegundos);
        return false;
    }

    private void DetenerProceso()
    {
        var proceso = _proceso;
        if (proceso is null)
        {
            return;
        }

        _proceso = null;
        try
        {
            proceso.Detener();
            LogSidecarDetenido();
        }
        catch (Exception ex)
        {
            LogNoSePudoDetener(ex);
        }
        finally
        {
            proceso.Dispose();
        }
    }

    /// <summary>Las rutas relativas se resuelven contra la carpeta de la aplicación; las absolutas se respetan.</summary>
    private string? ResolverRuta(string ruta)
    {
        return string.IsNullOrWhiteSpace(ruta) ? null : Path.GetFullPath(ruta, _directorioBase);
    }

    private int ObtenerPuerto()
    {
        return Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var uri) && uri.Port > 0 ? uri.Port : 8085;
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Sidecar fiscal: se usa el emulador de ARCA, no se lanza ningún proceso.")]
    private partial void LogEmuladorActivo();

    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Sidecar fiscal: ya responde en /health, se usa el existente y no se detendrá al salir.")]
    private partial void LogSidecarYaActivo();

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Sidecar fiscal: no responde y no puede lanzarse ({Motivo}). La facturación quedará en contingencia.")]
    private partial void LogNoSePuedeLanzar(string motivo);

    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Sidecar fiscal: lanzado {Ruta} en el puerto {Puerto}.")]
    private partial void LogSidecarLanzado(string ruta, int puerto);

    [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Sidecar fiscal: responde en /health.")]
    private partial void LogSidecarListo();

    [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "Sidecar fiscal: el proceso terminó antes de responder (código de salida {Codigo}).")]
    private partial void LogSidecarTerminoAntesDeTiempo(int codigo);

    [LoggerMessage(EventId = 7, Level = LogLevel.Warning, Message = "Sidecar fiscal: no respondió en /health en {Segundos} s. La facturación quedará en contingencia hasta que responda.")]
    private partial void LogSidecarNoRespondio(int segundos);

    [LoggerMessage(EventId = 8, Level = LogLevel.Information, Message = "Sidecar fiscal: proceso detenido.")]
    private partial void LogSidecarDetenido();

    [LoggerMessage(EventId = 9, Level = LogLevel.Warning, Message = "Sidecar fiscal: no se pudo detener el proceso.")]
    private partial void LogNoSePudoDetener(Exception ex);

    [LoggerMessage(EventId = 10, Level = LogLevel.Error, Message = "Sidecar fiscal: falló el arranque. La aplicación continúa y la facturación queda en contingencia.")]
    private partial void LogArranqueFallido(Exception ex);

    [LoggerMessage(EventId = 11, Level = LogLevel.Information, Message = "[sidecar] {Linea}")]
    private partial void LogSalidaSidecar(string linea);

    [LoggerMessage(EventId = 12, Level = LogLevel.Warning, Message = "[sidecar] {Linea}")]
    private partial void LogErrorSidecar(string linea);

    [LoggerMessage(EventId = 13, Level = LogLevel.Warning, Message = "Sidecar fiscal: no responde ({Fallos} chequeos seguidos); se relanza.")]
    private partial void LogSidecarNoResponde(int fallos);

    [LoggerMessage(EventId = 14, Level = LogLevel.Information, Message = "Sidecar fiscal: el sidecar existente dejó de responder ({Fallos} chequeos seguidos); se lanza uno propio.")]
    private partial void LogAdoptadoCaido(int fallos);

    [LoggerMessage(EventId = 15, Level = LogLevel.Information, Message = "Sidecar fiscal: relanzado.")]
    private partial void LogSidecarRelanzado();

    [LoggerMessage(EventId = 16, Level = LogLevel.Warning, Message = "Sidecar fiscal: el relanzamiento falló; próximo intento en {Segundos} s.")]
    private partial void LogRelanzamientoFallido(int segundos);

    [LoggerMessage(EventId = 17, Level = LogLevel.Error, Message = "Sidecar fiscal: falló un ciclo de supervisión. La supervisión continúa.")]
    private partial void LogSupervisionFallida(Exception ex);
}
