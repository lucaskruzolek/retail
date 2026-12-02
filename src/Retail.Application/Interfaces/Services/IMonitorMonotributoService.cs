using Retail.Application.DTOs.Monotributo;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Monitor de categoría del monotributo (Módulo 5.7, RF-35): dice en qué categoría debería estar el comercio, cuánto
/// le falta para el tope y qué controles complementarios (coherencia, compras, precio máximo) están en alerta. Solo
/// lectura y solo para el Gerente (MM-16).
/// </summary>
public interface IMonitorMonotributoService
{
    /// <summary>
    /// Calcula la situación a hoy (hora argentina). Si el emisor no es monotributista, devuelve <c>Aplica = false</c>; si
    /// no hay una escala vigente, <c>HayEscala = false</c>; en ambos casos sin lanzar.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
    Task<SituacionMonotributoDto> ObtenerSituacionAsync(int idActor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Exporta a PDF EXACTAMENTE la situación recibida (lo que se ve en pantalla), sin volver a consultar la base (MM-20).
    /// No cierra el <paramref name="destino"/>.
    /// </summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
    Task ExportarPdfAsync(int idActor, SituacionMonotributoDto situacion, Stream destino, CancellationToken cancellationToken = default);
}
