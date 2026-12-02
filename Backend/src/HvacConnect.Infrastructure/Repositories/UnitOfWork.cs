using HvacConnect.Core.Domain.Entities;
using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Storage;

namespace HvacConnect.Infrastructure.Repositories;

/// <summary>
/// One database session: a repository per aggregate plus save and transaction control.
/// Registered per request, so every service in a request shares the same change tracker.
/// </summary>
public interface IUnitOfWork
{
    IUserRepository Users { get; }
    IRepository<Vendor> Vendors { get; }
    IRepository<CanonicalCustomer> CanonicalCustomers { get; }
    IRepository<BrandCustomerAccount> BrandCustomerAccounts { get; }
    IRepository<SiteLocation> SiteLocations { get; }
    IRepository<SiteLocationHistory> SiteLocationHistories { get; }
    IRepository<AssetEquipment> AssetEquipment { get; }
    IRepository<ServiceTicket> ServiceTickets { get; }
    IRepository<TicketComment> TicketComments { get; }
    IRepository<ImportJob> ImportJobs { get; }
    IRepository<ImportRow> ImportRows { get; }
    IRepository<DuplicateCandidate> DuplicateCandidates { get; }
    IRepository<VendorOnboardingChecklist> VendorOnboardingChecklists { get; }
    IRepository<RefreshToken> RefreshTokens { get; }

    /// <summary>
    /// The underlying context, for the import pipeline and onboarding checklist helpers that are shared
    /// with the console app and therefore take an <see cref="HvacDbContext"/> directly.
    /// </summary>
    HvacDbContext Context { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default);
}

public sealed class UnitOfWork : IUnitOfWork
{
    public UnitOfWork(HvacDbContext context)
    {
        Context = context;
        Users = new UserRepository(context.Users);
        Vendors = new Repository<Vendor>(context.Vendors);
        CanonicalCustomers = new Repository<CanonicalCustomer>(context.CanonicalCustomers);
        BrandCustomerAccounts = new Repository<BrandCustomerAccount>(context.BrandCustomerAccounts);
        SiteLocations = new Repository<SiteLocation>(context.SiteLocations);
        SiteLocationHistories = new Repository<SiteLocationHistory>(context.SiteLocationHistories);
        AssetEquipment = new Repository<AssetEquipment>(context.AssetEquipment);
        ServiceTickets = new Repository<ServiceTicket>(context.ServiceTickets);
        TicketComments = new Repository<TicketComment>(context.TicketComments);
        ImportJobs = new Repository<ImportJob>(context.ImportJobs);
        ImportRows = new Repository<ImportRow>(context.ImportRows);
        DuplicateCandidates = new Repository<DuplicateCandidate>(context.DuplicateCandidates);
        VendorOnboardingChecklists = new Repository<VendorOnboardingChecklist>(context.VendorOnboardingChecklists);
        RefreshTokens = new Repository<RefreshToken>(context.RefreshTokens);
    }

    public HvacDbContext Context { get; }
    public IUserRepository Users { get; }
    public IRepository<Vendor> Vendors { get; }
    public IRepository<CanonicalCustomer> CanonicalCustomers { get; }
    public IRepository<BrandCustomerAccount> BrandCustomerAccounts { get; }
    public IRepository<SiteLocation> SiteLocations { get; }
    public IRepository<SiteLocationHistory> SiteLocationHistories { get; }
    public IRepository<AssetEquipment> AssetEquipment { get; }
    public IRepository<ServiceTicket> ServiceTickets { get; }
    public IRepository<TicketComment> TicketComments { get; }
    public IRepository<ImportJob> ImportJobs { get; }
    public IRepository<ImportRow> ImportRows { get; }
    public IRepository<DuplicateCandidate> DuplicateCandidates { get; }
    public IRepository<VendorOnboardingChecklist> VendorOnboardingChecklists { get; }
    public IRepository<RefreshToken> RefreshTokens { get; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Context.SaveChangesAsync(cancellationToken);

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default) =>
        Context.Database.BeginTransactionAsync(cancellationToken);
}
