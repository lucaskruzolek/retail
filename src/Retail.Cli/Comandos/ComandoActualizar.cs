using Microsoft.Extensions.Logging;
using Retail.Application.DTOs.Actualizaciones;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Application.Interfaces.Services;

namespace Retail.Cli.Comandos;

/// <summary>
/// <c>actualizar</c> y <c>actualizar --revertir</c>: aplican (o deshacen) una versión del producto (Track 6.8, AU-2). Los
/// ejecuta la tarea programada como <c>SYSTEM</c>; <c>Retail.App</c> nunca escribe en Program Files.
/// </summary>
/// <remarks>
/// El agente no tiene log (Application no lo conoce) y no lanza por fallas esperables: devuelve un resultado y este
/// comando lo escribe en la consola del operador y en el log de Serilog, con el nivel que corresponde. El código de salida
/// distingue "nada que hacer / hecho" (<see cref="CodigoSalida.Exito"/>) de "se reintentará"
/// (<see cref="CodigoSalida.Postergada"/>) y de "falló" (<see cref="CodigoSalida.Fallo"/>), para que la tarea lo registre.
/// </remarks>
internal sealed class ComandoActualizar
{
    private const string ArgumentoRevertir = "--revertir";

    private readonly IAgenteActualizacion _agente;
    private readonly ITareaActualizacion _tarea;
    private readonly ILogger<ComandoActualizar> _logger;

    public ComandoActualizar(IAgenteActualizacion agente, ITareaActualizacion tarea, ILogger<ComandoActualizar> logger)
    {
        _tarea = tarea ?? throw new ArgumentNullException(nameof(tarea));
        _agente = agente ?? throw new ArgumentNullException(nameof(agente));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<int> EjecutarAsync(string[] argumentos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(argumentos);

        bool revertir;
        switch (argumentos)
        {
            case []:
                revertir = false;
                break;
            case [ArgumentoRevertir]:
                revertir = true;
                break;
            default:
                Console.Error.WriteLine("Uso: Retail.Cli actualizar [--revertir]");
                return CodigoSalida.UsoIncorrecto;
        }

        _tarea.PermitirInicioAUsuarios();

        var resultado = revertir
            ? await _agente.RevertirAsync(cancellationToken)
            : await _agente.EjecutarAsync(cancellationToken);

        Escribir(resultado);
        return Traducir(resultado.Resultado);
    }

    /// <summary>
    /// Traduce el desenlace del agente al código de salida del proceso.
    /// </summary>
    internal static int Traducir(ResultadoActualizacion resultado) => resultado switch
    {
        ResultadoActualizacion.NoConfigurada or ResultadoActualizacion.SinNovedades or ResultadoActualizacion.Aplicada
            => CodigoSalida.Exito,
        ResultadoActualizacion.Postergada => CodigoSalida.Postergada,
        _ => CodigoSalida.Fallo
    };

    private void Escribir(ResultadoActualizacionDto resultado)
    {
        if (resultado.Resultado == ResultadoActualizacion.Fallida)
        {
            Console.Error.WriteLine(resultado.Mensaje);
        }
        else
        {
            Console.WriteLine(resultado.Mensaje);
        }

        var nivel = resultado.Resultado switch
        {
            ResultadoActualizacion.Postergada => LogLevel.Warning,
            ResultadoActualizacion.Fallida => LogLevel.Error,
            _ => LogLevel.Information
        };

        if (_logger.IsEnabled(nivel))
        {
            _logger.Log(nivel, "Actualización {Resultado}: {Mensaje}", resultado.Resultado, resultado.Mensaje);
        }
    }
}
