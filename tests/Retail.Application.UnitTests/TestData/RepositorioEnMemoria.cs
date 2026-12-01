using System.Linq.Expressions;
using Retail.Application.Interfaces.Persistence;
using Retail.Domain.Common;

namespace Retail.Application.UnitTests.TestData;

/// <summary>
/// Repositorio de prueba respaldado por una lista: evalúa los predicados de verdad, así que un test puede cargar
/// varios agregados y dejar que el servicio los busque como lo haría contra la base. Respeta el borrado lógico.
/// </summary>
internal sealed class RepositorioEnMemoria<T> : IRepository<T>
    where T : BaseEntity, IAggregateRoot
{
    private readonly List<T> _entidades = [];

    public IReadOnlyList<T> Entidades => _entidades;

    public RepositorioEnMemoria<T> Con(params T[] entidades)
    {
        _entidades.AddRange(entidades);
        return this;
    }

    public RepositorioEnMemoria<T> Quitar(T entidad)
    {
        _entidades.Remove(entidad);
        return this;
    }

    public Task<T?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return GetByIdAsync(id, includeDeleted: false, cancellationToken);
    }

    public Task<T?> GetByIdAsync(int id, bool includeDeleted, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_entidades.FirstOrDefault(e => e.Id == id && (includeDeleted || !e.IsDeleted)));
    }

    public Task<T?> GetByIdWithIncludesAsync(
        int id,
        CancellationToken cancellationToken = default,
        params Expression<Func<T, object>>[] includes)
    {
        return GetByIdAsync(id, includeDeleted: false, cancellationToken);
    }

    public Task<IReadOnlyList<T>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        return ListAllAsync(includeDeleted: false, cancellationToken);
    }

    public Task<IReadOnlyList<T>> ListAllAsync(bool includeDeleted, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<T>>(_entidades.Where(e => includeDeleted || !e.IsDeleted).ToList());
    }

    public Task<IReadOnlyList<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
    {
        return FindAsync(predicate, includeDeleted: false, cancellationToken);
    }

    public Task<IReadOnlyList<T>> FindAsync(
        Expression<Func<T, bool>> predicate,
        bool includeDeleted,
        CancellationToken cancellationToken = default)
    {
        var compilado = predicate.Compile();
        return Task.FromResult<IReadOnlyList<T>>(
            _entidades.Where(e => (includeDeleted || !e.IsDeleted) && compilado(e)).ToList());
    }

    public Task<T> AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        _entidades.Add(entity);
        return Task.FromResult(entity);
    }

    public Task UpdateAsync(T entity, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task DeleteAsync(T entity, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}
