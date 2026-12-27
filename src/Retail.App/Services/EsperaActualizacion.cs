using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;
using Retail.Domain.Enums;

namespace Retail.App.Services;

/// <summary>
/// Con la sesión ya cerrada, espera a que el servidor termine y a que la tarea instale la versión nueva en esta PC (AU-20).
/// </summary>
public sealed class EsperaActualizacion
{
    public const string TextoServidor = "Esperando que el servidor empiece la actualización";
    public const string TextoInstalando = "Instalando la versión nueva en esta PC";

    public const string MotivoServidorNoEmpezo =
        "El servidor no empezó la actualización. En la PC servidor, abra PowerShell como administrador en " +
        @"C:\Program Files\Retail POS\actual, ejecute .\registrar-tarea-actualizacion.ps1 y vuelva a intentarlo.";

    public static readonly TimeSpan IntervaloDeSondeo = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(40);

    /// <summary>Cada cuánto se vuelve a pedir la tarea mientras el servidor no da señales.</summary>
    public static readonly TimeSpan IntervaloDeSolicitud = TimeSpan.FromSeconds(30);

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
    /// Vuelve cuando en esta PC quedó activa la versión nueva o cuando ya no hay nada que esperar (se canceló, falló o la
    /// tarea no puede iniciarse), con el motivo.
    /// </summary>
    public async Task<ResultadoEspera> EsperarAsync(
        IProgress<ProgresoActualizacionDto>? progreso,
        CancellationToken cancellationToken = default)
    {
        var instalando = new ProgresoActualizacionDto(null, TextoInstalando);
        var proximaSolicitud = _reloj.GetUtcNow();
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
                    progreso?.Report(avance.Progreso ?? new ProgresoActualizacionDto(null, TextoServidor));

                    // Si esta PC es el servidor, la tarea pudo haber mirado la base justo antes de la aprobación.
                    if (avance.Progreso is null && _reloj.GetUtcNow() >= proximaSolicitud && !_tarea.EstaEnEjecucion())
                    {
                        _tarea.Solicitar();
                        proximaSolicitud = _reloj.GetUtcNow() + IntervaloDeSolicitud;
                    }
                }
                else if (avance.VersionInstaladaCambio)
                {
                    return new ResultadoEspera(true);
                }
                else if (esperoAlServidor && MotivoSinVersionNueva(avance) is { } motivo)
                {
                    return new ResultadoEspera(false, motivo);
                }
                else if (!_tarea.EstaEnEjecucion())
                {
                    if (solicitudes == SolicitudesMaximas || !_tarea.Solicitar())
                    {
                        return new ResultadoEspera(false, "La tarea de actualización de esta PC no pudo instalar la versión nueva.");
                    }

                    solicitudes++;
                    progreso?.Report(instalando);
                }
                else
                {
                    progreso?.Report(avance.Progreso ?? instalando);
                }
            }

            await _esperar(IntervaloDeSondeo, cancellationToken);
        }

        return new ResultadoEspera(false, "La actualización tardó más de lo esperado.");
    }

    /// <summary>El servidor ya no trabaja: por qué no hay nada que instalar en esta PC, o <c>null</c> si la aplicó.</summary>
    private static string? MotivoSinVersionNueva(AvanceActualizacionDto avance) => avance.UltimoEstado switch
    {
        EstadoActualizacionEnum.Fallida => avance.UltimoDetalle ?? "El servidor no pudo aplicar la versión nueva.",
        EstadoActualizacionEnum.Cancelada => "Se canceló la actualización.",
        EstadoActualizacionEnum.Aprobada => MotivoServidorNoEmpezo,
        _ => null
    };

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
