using Retail.Application.DTOs.Monotributo;

namespace Retail.Application.Interfaces.Services;

/// <summary>
/// Administración de la escala de categorías del monotributo (Módulo 5.7, MM-02 a MM-05). ARCA la actualiza dos veces por
/// año: cada actualización es una escala nueva con su fecha de vigencia. Solo para el Gerente.
/// </summary>
/// <exception cref="Domain.Exceptions.OperacionNoAutorizadaException">El actor no existe, está dado de baja o no es Gerente.</exception>
public interface IEscalaMonotributoService
{
    /// <summary>Escala vigente a hoy (hora argentina), o <c>null</c> si no hay ninguna.</summary>
    Task<EscalaMonotributoDto?> ObtenerVigenteAsync(int idActor, CancellationToken cancellationToken = default);

    /// <summary>Todas las escalas, de la más reciente a la más antigua.</summary>
    Task<IReadOnlyList<EscalaMonotributoDto>> ListarAsync(int idActor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Crea una escala nueva que copia los valores de la vigente, con otra fecha de vigencia, lista para editar (MM-04). La
    /// fuente queda como «Copia de la escala vigente desde dd/MM/yyyy».
    /// </summary>
    /// <exception cref="Domain.Exceptions.DomainException">
    /// No hay escala vigente, la fecha no es posterior a la de la vigente o ya existe una escala con esa fecha.
    /// </exception>
    Task<EscalaMonotributoDto> CrearDesdeVigenteAsync(
        int idActor,
        DateOnly vigenteDesde,
        CancellationToken cancellationToken = default);

    /// <summary>Reemplaza los valores de una escala. La fecha de vigencia no cambia.</summary>
    /// <exception cref="FluentValidation.ValidationException">Algún dato no es válido.</exception>
    /// <exception cref="Domain.Exceptions.DomainException">La escala no existe o los datos incumplen sus invariantes.</exception>
    Task<EscalaMonotributoDto> ActualizarAsync(
        int idActor,
        int idEscala,
        ActualizarEscalaMonotributoDto dto,
        CancellationToken cancellationToken = default);
}
