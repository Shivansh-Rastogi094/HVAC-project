using HvacConnect.Core.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Infrastructure.Repositories;

/// <summary>User lookups that are repeated across the API.</summary>
public interface IUserRepository : IRepository<User>
{
    /// <summary>The active user with this id, or null.</summary>
    Task<User?> GetActiveAsync(int? id, CancellationToken cancellationToken = default);
    /// <summary>The user with this (already normalised) email, with vendor and customer loaded.</summary>
    Task<User?> GetByEmailWithOrganisationAsync(string email, CancellationToken cancellationToken = default);
    /// <summary>The active user with this id, with vendor and customer loaded.</summary>
    Task<User?> GetActiveWithOrganisationAsync(int? id, CancellationToken cancellationToken = default);
    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default);
}

public sealed class UserRepository(DbSet<User> set) : Repository<User>(set), IUserRepository
{
    public Task<User?> GetActiveAsync(int? id, CancellationToken cancellationToken = default) =>
        id is null ? Task.FromResult<User?>(null) : Set.FirstOrDefaultAsync(u => u.Id == id && u.IsActive, cancellationToken);

    public Task<User?> GetByEmailWithOrganisationAsync(string email, CancellationToken cancellationToken = default) =>
        Set.Include(u => u.Vendor).Include(u => u.Customer).SingleOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<User?> GetActiveWithOrganisationAsync(int? id, CancellationToken cancellationToken = default) =>
        id is null ? Task.FromResult<User?>(null)
            : Set.Include(u => u.Vendor).Include(u => u.Customer).FirstOrDefaultAsync(u => u.Id == id && u.IsActive, cancellationToken);

    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken = default) =>
        Set.AnyAsync(u => u.Email == email, cancellationToken);
}
