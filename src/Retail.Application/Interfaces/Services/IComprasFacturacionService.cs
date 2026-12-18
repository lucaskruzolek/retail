using Retail.Application.DTOs.Monotributo;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Herramienta "Compras y facturación" del monitor del monotributo (MM-27): compara, período por período, las compras
/// facturadas con lo facturado. Exclusiva del Gerente, como el monitor.
/// </summary>
public interface IComprasFacturacionService
{
    /// <summary>Arma la serie según los parámetros del filtro.</summary>
    /// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no es un Gerente activo.</exception>
    /// <exception cref="FluentValidation.ValidationException">Algún parámetro no es válido.</exception>
    Task<ComprasFacturacionDto> ObtenerAsync(
        int idActor,
        FiltroComprasFacturacionDto filtro,
        CancellationToken cancellationToken = default);
}
