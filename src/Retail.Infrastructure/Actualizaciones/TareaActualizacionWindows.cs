using Microsoft.Extensions.Logging;
using Retail.Application.Interfaces.Infrastructure;

namespace Retail.Infrastructure.Actualizaciones;

/// <summary>
/// Inicia y consulta la tarea programada con la API COM del Programador de tareas (<c>Schedule.Service</c>). Se usa COM y no
/// <c>schtasks.exe</c> porque la salida de ese comando está traducida al idioma de Windows.
/// </summary>
/// <remarks>
/// Un usuario común puede iniciarla porque <c>registrar-tarea-actualizacion.ps1</c> le da a Usuarios lectura y ejecución
/// sobre la tarea, nunca modificación: qué se ejecuta y con qué argumentos lo sigue decidiendo solo un administrador.
/// </remarks>
public sealed class TareaActualizacionWindows : ITareaActualizacion
{
    /// <summary>Debe coincidir con <c>$NombreTarea</c> de <c>registrar-tarea-actualizacion.ps1</c>.</summary>
    internal const string NombreTarea = "Retail - Actualización automática";

    // TASK_STATE_RUNNING de la API del Programador de tareas.
    private const int EstadoCorriendo = 4;

    private readonly ILogger<TareaActualizacionWindows> _logger;

    public TareaActualizacionWindows(ILogger<TareaActualizacionWindows> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool Solicitar()
    {
        try
        {
            if (ObtenerTarea() is not { } tarea)
            {
                return false;
            }

            tarea.Run(null);
            return true;
        }
        catch (Exception ex)
        {
            // Sin registrar (desarrollo) o sin permiso (falta volver a correr el script): queda el ciclo periódico.
            _logger.LogInformation(ex, "No se pudo iniciar la tarea de actualización; correrá en su próximo ciclo");
            return false;
        }
    }

    public bool EstaEnEjecucion()
    {
        try
        {
            return ObtenerTarea() is { } tarea && (int)tarea.State == EstadoCorriendo;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo consultar la tarea de actualización");
            return false;
        }
    }

    private static dynamic? ObtenerTarea()
    {
        if (!OperatingSystem.IsWindows() || Type.GetTypeFromProgID("Schedule.Service") is not { } tipo)
        {
            return null;
        }

        dynamic servicio = Activator.CreateInstance(tipo)!;
        servicio.Connect();
        return servicio.GetFolder("\\").GetTask(NombreTarea);
    }
}
