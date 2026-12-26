using Retail.Application.DTOs.Nube;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>
/// Puerto hacia las listas y los presupuestos creados en la nube que esperan ser importados. Sus operaciones lanzan
/// <see cref="Exceptions.NubeNoDisponibleException"/> si no hay conexión.
/// </summary>
public interface IBandejaNube
{
    /// <summary>Falso si esta PC no tiene el acceso a la nube configurado: no hay nada que consultar.</summary>
    bool EstaConfigurada { get; }

    Task<IReadOnlyList<ListaPendienteDto>> ObtenerListasAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PresupuestoPendienteDto>> ObtenerPresupuestosAsync(CancellationToken cancellationToken = default);

    Task MarcarListaImportadaAsync(Guid id, int idLista, CancellationToken cancellationToken = default);

    Task RechazarListaAsync(Guid id, string motivo, CancellationToken cancellationToken = default);

    Task MarcarPresupuestoImportadoAsync(Guid id, int idPresupuesto, CancellationToken cancellationToken = default);

    Task RechazarPresupuestoAsync(Guid id, string motivo, CancellationToken cancellationToken = default);
}
