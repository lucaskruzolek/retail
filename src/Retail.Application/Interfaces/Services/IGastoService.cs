using Retail.Application.DTOs.Gastos;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Registro y consulta de los gastos del negocio. Todas las operaciones son del Gerente (G-7): son datos financieros
/// del comercio, y el servicio vuelve a leer al actor en cada llamada.
/// </summary>
public interface IGastoService
{
    Task<GastoDto> RegistrarAsync(int idActor, DatosGastoDto datos, CancellationToken cancellationToken = default);

    Task<GastoDto> CorregirAsync(int idActor, int idGasto, DatosGastoDto datos, CancellationToken cancellationToken = default);

    /// <summary>Da de baja lógica un gasto (Ley 3): deja de sumar en la lista, el tablero y el monotributo.</summary>
    Task AnularAsync(int idActor, int idGasto, CancellationToken cancellationToken = default);

    Task<ListadoGastosDto> ListarAsync(int idActor, FiltroGastosDto filtro, CancellationToken cancellationToken = default);
}
