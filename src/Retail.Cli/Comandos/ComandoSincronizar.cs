using Microsoft.Extensions.Logging;
using Retail.Application.Exceptions;
using Retail.Application.Interfaces.Infrastructure;
using Retail.Cli.Consola;

namespace Retail.Cli.Comandos;

/// <summary>
/// <c>sincronizar</c>: sube a la copia en la nube lo que cambió en la base. Lo ejecuta el Programador de tareas cada pocos
/// minutos; sin Internet no es un error: se posterga hasta la próxima ejecución.
/// </summary>
internal sealed class ComandoSincronizar
{
    private const string OpcionCompleto = "--completo";

    private readonly IEsquemaBaseDatos _esquema;
    private readonly IEquipoServidor _equipoServidor;
    private readonly ISubidaNube _subida;
    private readonly ILogger<ComandoSincronizar> _logger;

    public ComandoSincronizar(
        IEsquemaBaseDatos esquema,
        IEquipoServidor equipoServidor,
        ISubidaNube subida,
        ILogger<ComandoSincronizar> logger)
    {
        _esquema = esquema ?? throw new ArgumentNullException(nameof(esquema));
        _equipoServidor = equipoServidor ?? throw new ArgumentNullException(nameof(equipoServidor));
        _subida = subida ?? throw new ArgumentNullException(nameof(subida));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<int> EjecutarAsync(string[] argumentos)
    {
        if (argumentos.Any(a => a != OpcionCompleto))
        {
            Console.Error.WriteLine($"Argumento desconocido. Uso: Retail.Cli sincronizar [{OpcionCompleto}]");
            return CodigoSalida.UsoIncorrecto;
        }

        if (!_subida.EstaConfigurada)
        {
            Console.Error.WriteLine("Esta PC no tiene acceso a la nube: falta Nube:TokenCifrado en appsettings.local.json (Retail.Cli cifrar-token-nube).");
            return CodigoSalida.Fallo;
        }

        using var cancelacion = new CancelacionConsola();

        var esquema = await _esquema.ObtenerEstadoAsync(cancelacion.Token);
        if (!esquema.EstaAlDia)
        {
            return Postergar("la base no responde o no está al día con esta versión (Retail.Cli estado).");
        }

        // Dos bases subiendo a la misma copia se pisarían entre sí.
        var servidor = await _equipoServidor.ObtenerAsync(cancelacion.Token);
        if (!servidor.EsEstaPc)
        {
            Console.Error.WriteLine($"La sincronización solo se ejecuta en la PC servidor ({servidor.NombreEquipoServidor}).");
            return CodigoSalida.Fallo;
        }

        try
        {
            var resultado = await _subida.SubirAsync(argumentos.Contains(OpcionCompleto), cancelacion.Token);
            Console.WriteLine($"Copia en la nube actualizada: {resultado.FilasSubidas:N0} filas subidas, {resultado.FilasBorradas:N0} quitadas.");
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Copia en la nube: {Subidas} filas subidas, {Borradas} quitadas", resultado.FilasSubidas, resultado.FilasBorradas);
            }

            if (resultado.TablasConError.Count > 0)
            {
                Console.Error.WriteLine($"No se pudieron actualizar: {string.Join(", ", resultado.TablasConError)}. El motivo está en el log.");
                return CodigoSalida.Fallo;
            }

            return CodigoSalida.Exito;
        }
        catch (NubeNoDisponibleException ex)
        {
            return Postergar(ex.Message);
        }
    }

    private int Postergar(string motivo)
    {
        Console.Error.WriteLine($"Sincronización postergada: {motivo}");
        _logger.LogWarning("Sincronización con la nube postergada: {Motivo}", motivo);
        return CodigoSalida.Postergada;
    }
}
