using Retail.Application.DTOs.Actualizaciones;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Agente privilegiado que ejecuta <c>Retail.Cli actualizar</c> (AU-2). No lanza por fallas esperables: devuelve un
/// <see cref="ResultadoActualizacionDto"/> con el motivo.
/// </summary>
public interface IAgenteActualizacion
{
    /// <summary>
    /// Un ciclo del flujo de actualización: en la PC servidor descarga, migra y activa la versión aprobada; en una
    /// terminal espera al servidor y activa la versión ya migrada.
    /// </summary>
    Task<ResultadoActualizacionDto> EjecutarAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Emergencia local: vuelve a la versión anterior instalada si es compatible con la base actual. No se registra en
    /// la base (AU-10).
    /// </summary>
    Task<ResultadoActualizacionDto> RevertirAsync(CancellationToken cancellationToken = default);
}
