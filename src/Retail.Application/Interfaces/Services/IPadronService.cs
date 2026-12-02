using Retail.Application.DTOs.Fiscal;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Consulta del padrón de ARCA al cargar o modificar un cliente (Módulo 5.6, RF-34). Solo sugiere datos: no guarda nada
/// (PA-10) y ninguna falla de ARCA se lanza como excepción (PA-15), salvo la cancelación del llamador.
/// </summary>
public interface IPadronService
{
    /// <summary>La consulta está disponible solo con la facturación activa: hay CUIT del comercio cargado (PA-16).</summary>
    Task<bool> EstaDisponibleAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Consulta un CUIT en el padrón. Si el CUIT no es válido o la facturación está inactiva, devuelve
    /// <see cref="EstadoConsultaPadronEnum.NoDisponible"/> sin salir a la red (PA-07).
    /// </summary>
    Task<ResultadoConsultaPadronDto> ConsultarAsync(string cuit, CancellationToken cancellationToken = default);
}
