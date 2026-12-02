using FluentValidation;
using Retail.Application.DTOs.Monotributo;
using Retail.Application.Interfaces.Persistence;
using Retail.Application.Interfaces.Services;
using Retail.Application.Services.Monotributo;
using Retail.Application.Services.Reportes;
using Retail.Domain.Entities;
using Retail.Domain.Exceptions;

namespace Retail.Application.Services;

/// <summary>
/// Administración de la escala del monotributo (Módulo 5.7). Solo el Gerente. La lectura va por el puerto de consultas
/// (sin seguimiento, ordenada en SQL); la escritura, siempre por la raíz <see cref="EscalaMonotributo"/> y su
/// repositorio, que es quien custodia las invariantes de las once categorías.
/// </summary>
public class EscalaMonotributoService : IEscalaMonotributoService
{
    private readonly IMonotributoQueryService _consultas;
    private readonly IRepository<EscalaMonotributo> _escalas;
    private readonly IRepository<Usuario> _usuarios;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IValidator<ActualizarEscalaMonotributoDto> _validador;
    private readonly TimeProvider _reloj;

    public EscalaMonotributoService(
        IMonotributoQueryService consultas,
        IRepository<EscalaMonotributo> escalas,
        IRepository<Usuario> usuarios,
        IUnitOfWork unitOfWork,
        IValidator<ActualizarEscalaMonotributoDto> validador,
        TimeProvider reloj)
    {
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _escalas = escalas ?? throw new ArgumentNullException(nameof(escalas));
        _usuarios = usuarios ?? throw new ArgumentNullException(nameof(usuarios));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _validador = validador ?? throw new ArgumentNullException(nameof(validador));
        _reloj = reloj ?? throw new ArgumentNullException(nameof(reloj));
    }

    public async Task<EscalaMonotributoDto?> ObtenerVigenteAsync(int idActor, CancellationToken cancellationToken = default)
    {
        await AutorizarAsync(idActor, cancellationToken);

        var vigente = await _consultas.ObtenerEscalaVigenteAsync(_reloj.HoyLocal(), cancellationToken);

        return vigente is null ? null : MapeoMonotributo.ADto(vigente);
    }

    public async Task<IReadOnlyList<EscalaMonotributoDto>> ListarAsync(int idActor, CancellationToken cancellationToken = default)
    {
        await AutorizarAsync(idActor, cancellationToken);

        var escalas = await _consultas.ListarEscalasAsync(cancellationToken);

        return escalas.Select(MapeoMonotributo.ADto).ToList();
    }

    public async Task<EscalaMonotributoDto> CrearDesdeVigenteAsync(
        int idActor,
        DateOnly vigenteDesde,
        CancellationToken cancellationToken = default)
    {
        await AutorizarAsync(idActor, cancellationToken);

        var vigente = await _consultas.ObtenerEscalaVigenteAsync(_reloj.HoyLocal(), cancellationToken)
            ?? throw new DomainException("No hay una escala vigente para copiar.");

        if (vigenteDesde <= vigente.VigenteDesde)
        {
            throw new DomainException(
                $"La fecha de la escala nueva debe ser posterior al {vigente.VigenteDesde:dd/MM/yyyy}, cuando empezó la vigente.");
        }

        // Una sola escala activa por fecha (MM-04): se avisa acá con un mensaje claro y no con el error del índice único.
        var existentes = await _consultas.ListarEscalasAsync(cancellationToken);
        if (existentes.Any(e => e.VigenteDesde == vigenteDesde))
        {
            throw new DomainException($"Ya existe una escala que rige desde el {vigenteDesde:dd/MM/yyyy}.");
        }

        var nueva = EscalaMonotributo.Crear(
            vigenteDesde,
            $"Copia de la escala vigente desde {vigente.VigenteDesde:dd/MM/yyyy}",
            vigente.PrecioUnitarioMaximo,
            vigente.PorcentajeComprasExclusion,
            vigente.Categorias.Select(MapeoMonotributo.AValores));

        await _escalas.AddAsync(nueva, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapeoMonotributo.ADto(nueva);
    }

    public async Task<EscalaMonotributoDto> ActualizarAsync(
        int idActor,
        int idEscala,
        ActualizarEscalaMonotributoDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        await AutorizarAsync(idActor, cancellationToken);
        await _validador.ValidateAndThrowAsync(dto, cancellationToken);

        // Con seguimiento y con sus categorías: la raíz las modifica en su lugar y conserva su identidad.
        var escala = await _escalas.GetByIdWithIncludesAsync(idEscala, cancellationToken, e => e.Categorias)
            ?? throw new DomainException("La escala del monotributo no existe.");

        escala.ActualizarValores(
            dto.Fuente,
            dto.PrecioUnitarioMaximo,
            dto.PorcentajeComprasExclusion,
            dto.Categorias.Select(MapeoMonotributo.AValores));

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapeoMonotributo.ADto(escala);
    }

    private async Task AutorizarAsync(int idActor, CancellationToken cancellationToken)
    {
        _ = await AutorizacionGerente.ExigirAsync(
            _usuarios,
            idActor,
            "Solo un Gerente puede administrar la escala del monotributo.",
            cancellationToken);
    }
}
