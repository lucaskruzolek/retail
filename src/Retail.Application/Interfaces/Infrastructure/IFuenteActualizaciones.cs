using Retail.Application.DTOs.Actualizaciones;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Puerto hacia el bucket de actualizaciones (AU-1, AU-12). Solo lee: las PC nunca escriben en él.
/// </summary>
public interface IFuenteActualizaciones
{
    /// <summary>
    /// Descarga los bytes exactos del manifiesto del canal y de su firma. Una falla de red lanza
    /// <see cref="HttpRequestException"/>.
    /// </summary>
    Task<ManifiestoFirmadoDto> ObtenerManifiestoAsync(string canal, CancellationToken cancellationToken = default);

    /// <summary>
    /// Descarga el paquete a <paramref name="rutaDestino"/> y devuelve su SHA-256 y tamaño reales, para que quien llama
    /// los compare con el manifiesto firmado.
    /// </summary>
    /// <param name="alAvanzar">Recibe los bytes descargados hasta el momento. La descarga la espera antes de seguir.</param>
    Task<DescargaPaqueteDto> DescargarPaqueteAsync(string rutaRelativa, string rutaDestino, Func<long, Task>? alAvanzar = null, CancellationToken cancellationToken = default);
}
