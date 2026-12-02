using System.Collections;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Infrastructure.Repositories;

/// <summary>EF Core implementation of <see cref="IRepository{TEntity}"/> backed by a <see cref="DbSet{TEntity}"/>.</summary>
public class Repository<TEntity> : IRepository<TEntity> where TEntity : class
{
    protected readonly DbSet<TEntity> Set;
    private readonly IQueryable<TEntity> _query;

    public Repository(DbSet<TEntity> set)
    {
        Set = set;
        _query = set;
    }

    // IQueryable: delegate to the DbSet so EF Core's query provider (and its async operators) are used.
    public Type ElementType => _query.ElementType;
    public Expression Expression => _query.Expression;
    public IQueryProvider Provider => _query.Provider;
    public IEnumerator<TEntity> GetEnumerator() => _query.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public IAsyncEnumerator<TEntity> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
        ((IAsyncEnumerable<TEntity>)Set).GetAsyncEnumerator(cancellationToken);

    public ValueTask<TEntity?> FindAsync(params object[] keyValues) => Set.FindAsync(keyValues);

    public Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default) =>
        EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(Set, predicate, cancellationToken);

    public Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default) =>
        EntityFrameworkQueryableExtensions.AnyAsync(Set, predicate, cancellationToken);

    public void Add(TEntity entity) => Set.Add(entity);
    public void AddRange(IEnumerable<TEntity> entities) => Set.AddRange(entities);
    public void Remove(TEntity entity) => Set.Remove(entity);
    public void RemoveRange(IEnumerable<TEntity> entities) => Set.RemoveRange(entities);
}
