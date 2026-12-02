using System.Linq.Expressions;

namespace HvacConnect.Infrastructure.Repositories;

/// <summary>
/// Generic repository over one entity set. It is queryable, so services can compose LINQ queries
/// (Where/Include/Select/ExecuteUpdateAsync) that EF Core still translates to a single SQL statement,
/// while writes go through Add/Remove and are committed by <see cref="IUnitOfWork.SaveChangesAsync"/>.
/// </summary>
public interface IRepository<TEntity> : IQueryable<TEntity>, IAsyncEnumerable<TEntity> where TEntity : class
{
    ValueTask<TEntity?> FindAsync(params object[] keyValues);
    Task<TEntity?> FirstOrDefaultAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    void Add(TEntity entity);
    void AddRange(IEnumerable<TEntity> entities);
    void Remove(TEntity entity);
    void RemoveRange(IEnumerable<TEntity> entities);
}
