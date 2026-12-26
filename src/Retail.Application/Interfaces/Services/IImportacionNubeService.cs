using Retail.Application.DTOs.Nube;

namespace Retail.Application.Interfaces.Services;

/// <summary>Trae a Retail las listas y los presupuestos que se crearon en la nube.</summary>
public interface IImportacionNubeService
{
    /// <summary>Falso si esta PC no tiene el acceso a la nube configurado.</summary>
    bool EstaConfigurada { get; }

    /// <param name="idUsuario">Usuario que queda registrado como autor de lo importado.</param>
    /// <exception cref="Exceptions.NubeNoDisponibleException">No se pudo consultar la nube.</exception>
    Task<ResultadoImportacionNubeDto> ImportarAsync(int idUsuario, CancellationToken cancellationToken = default);
}
