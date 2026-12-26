using Retail.Application.DTOs.Nube;

namespace Retail.Application.Interfaces.Infrastructure;

/// <summary>Puerto que mantiene al día la copia de la base en la nube (un solo sentido: la base local manda).</summary>
public interface ISubidaNube
{
    /// <summary>Falso si esta PC no tiene el acceso a la nube configurado.</summary>
    bool EstaConfigurada { get; }

    /// <summary>Sube las filas nuevas o modificadas desde la última vez y quita las que ya no existen.</summary>
    /// <param name="completa">Olvida lo ya subido y vuelve a subir todo.</param>
    Task<ResultadoSubidaNubeDto> SubirAsync(bool completa, CancellationToken cancellationToken = default);
}
