using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;

namespace Retail.App.Services;

/// <summary>
/// Con la sesión ya cerrada, espera a que el servidor termine y a que la tarea instale la versión nueva en esta PC (AU-20).
/// </summary>
public sealed class EsperaActualizacion
{
    public const string TextoServidor = "El servidor está aplicando la versión nueva…";
    public const string TextoInstalando = "Instalando la versión nueva en esta PC…";

    public static readonly TimeSpan IntervaloDeSondeo = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(40);

    // Una segunda oportunidad: la primera corrida puede haber mirado la base justo antes de que el servidor terminara.
    private const int SolicitudesMaximas = 2;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ITareaActualizacion _tarea;
    private readonly ILogger<EsperaActualizacion> _logger;
    private readonly TimeProvider _reloj;
    private readonly Func<TimeSpan, CancellationToken, Task> _esperar;

    public EsperaActualizacion(
        IServiceScopeFactory scopeFactory,
        ITareaActualizacion tarea,
        ILogger<EsperaActualizacion> logger,
        TimeProvider? reloj = null,
        Func<TimeSpan, CancellationToken, Task>? esperar = null)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _tarea = tarea ?? throw new ArgumentNullException(nameof(tarea));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
        _esperar = esperar ?? Task.Delay;
    }

    /// <summary>
    /// Devuelve <c>true</c> si en esta PC quedó activa una versión distinta de la que está corriendo, y <c>false</c> si ya no
    /// hay nada que esperar (se canceló, falló o la tarea no puede iniciarse).
    /// </summary>
    public async Task<bool> EsperarAsync(IProgress<string>? progreso, CancellationToken cancellationToken = default)
    {
        var limite = _reloj.GetUtcNow() + EsperaMaxima;
        var solicitudes = 0;
        var esperoAlServidor = false;

        while (_reloj.GetUtcNow() < limite)
        {
            // Sin respuesta de la base se sigue probando: el servidor puede estar ocupado migrando.
            if (await ObtenerAvanceAsync(cancellationToken) is { } avance)
            {
                if (avance.ServidorPendiente)
                {
                    esperoAlServidor = true;
                    progreso?.Report(TextoServidor);
                }
                else if (avance.VersionInstaladaCambio)
                {
                    return true;
                }
                else if (esperoAlServidor && avance.UltimaFallida)
                {
                    // El servidor volvió atrás mientras se lo esperaba: no hay nada que instalar en esta PC.
                    return false;
                }
                else if (!_tarea.EstaEnEjecucion())
                {
                    if (solicitudes == SolicitudesMaximas || !_tarea.Solicitar())
                    {
                        return false;
                    }

                    solicitudes++;
                    progreso?.Report(TextoInstalando);
                }
                else
                {
                    progreso?.Report(TextoInstalando);
                }
            }

            await _esperar(IntervaloDeSondeo, cancellationToken);
        }

        return false;
    }

    /// <summary>
    /// El servidor está migrando en este momento, así que no se debe abrir el inicio de sesión. Si la base no responde
    /// devuelve <c>false</c>: el diagnóstico de arranque lo explica mejor.
    /// </summary>
    public async Task<bool> ServidorAplicandoAsync()
    {
        return await ObtenerAvanceAsync(CancellationToken.None) is { AplicandoseEnElServidor: true };
    }

    private async Task<AvanceActualizacionDto?> ObtenerAvanceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IActualizacionService>().ObtenerAvanceAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "No se pudo consultar el avance de la actualización");
            return null;
        }
    }
}
