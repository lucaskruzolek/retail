namespace Retail.Infrastructure.ExternalServices.ArcaSdk;

/// <summary>
/// Canal compartido entre quien avisa (<see cref="ArcaClient"/>) y quien supervisa
/// (<see cref="ProcesoSidecarHostedService"/>). Al ser una pieza aparte, ninguno de los dos depende del otro y no hay
/// ciclo en el contenedor de dependencias. Es un semáforo de capacidad 1: las solicitudes repetidas se funden en una.
/// </summary>
internal sealed class SenalSupervisionSidecar : ISupervisorSidecar, IDisposable
{
    private readonly SemaphoreSlim _senal = new(0, 1);

    public void SolicitarVerificacion()
    {
        try
        {
            _senal.Release();
        }
        catch (SemaphoreFullException)
        {
            // Ya hay una verificación pendiente: alcanza con esa.
        }
        catch (ObjectDisposedException)
        {
            // La aplicación está cerrando.
        }
    }

    /// <summary>Espera la señal o el vencimiento del plazo. Devuelve verdadero si despertó por la señal.</summary>
    public Task<bool> EsperarAsync(TimeSpan plazo, CancellationToken cancellationToken)
    {
        return _senal.WaitAsync(plazo, cancellationToken);
    }

    /// <summary>Descarta una solicitud pendiente (por ejemplo, acumulada durante una espera creciente).</summary>
    public void Descartar()
    {
        _senal.Wait(0);
    }

    public void Dispose()
    {
        _senal.Dispose();
    }
}
