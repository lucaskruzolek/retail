using Retail.Application.DTOs.Monotributo;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Genera el PDF A4 del resumen del monitor del monotributo (Módulo 5.7, MM-20). Escribe en el <see cref="Stream"/>
/// recibido y no lo cierra, igual que <see cref="IExportadorListaPdf"/>: la ruta la elige la interfaz, de modo que un
/// fallo de escritura se reintenta.
/// </summary>
public interface IExportadorMonotributoPdf
{
    /// <summary>
    /// Escribe en <paramref name="destino"/> la situación recibida (lo que el Gerente ve en pantalla), sin consultar nada.
    /// </summary>
    Task ExportarAsync(SituacionMonotributoDto situacion, Stream destino, CancellationToken cancellationToken = default);
}
