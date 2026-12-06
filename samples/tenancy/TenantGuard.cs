// EXCERPT from the full (private) Lintel solution: src/Lintel.Infrastructure/Persistence/AppDbContext.cs
// plus ITenantOwned from src/Lintel.Domain/Entities.cs.
// Trimmed to the tenancy mechanics only. It does not build on its own: the real DbContext also maps
// Identity, organizations, invitations, subscriptions and webhook ledgers.

using Microsoft.EntityFrameworkCore;

namespace Lintel.Samples.Tenancy;

public interface ITenantOwned
{
    Guid OrganizationId { get; }
}

public sealed class TenantAccessException : Exception
{
}

public sealed class Project : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
}

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Project> Projects => Set<Project>();

    // Fail-closed by default: an empty tenant id means "no tenant", never "all tenants".
    internal Guid CurrentTenantId { get; private set; }
    internal bool BypassTenantFilter { get; private set; }

    // A service calls this after it has loaded the organization by slug AND verified membership.
    internal void UseTenant(Guid organizationId)
    {
        CurrentTenantId = organizationId;
        BypassTenantFilter = false;
    }

    // Only for trusted callers that did their own authorization (platform admin metrics, billing applier).
    internal void UsePlatform()
    {
        CurrentTenantId = Guid.Empty;
        BypassTenantFilter = true;
    }

    public override int SaveChanges()
    {
        GuardTenantWrites();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        GuardTenantWrites();
        return base.SaveChangesAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        // Read side: every query on a tenant-owned table is filtered, with no per-query Where() to forget.
        builder.Entity<Project>(entity =>
        {
            entity.HasQueryFilter(project =>
                BypassTenantFilter || (CurrentTenantId != Guid.Empty && project.OrganizationId == CurrentTenantId));
        });
    }

    // Write side: a row for another tenant is rejected before it reaches the database.
    private void GuardTenantWrites()
    {
        if (BypassTenantFilter)
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (CurrentTenantId == Guid.Empty || entry.Entity.OrganizationId != CurrentTenantId)
            {
                throw new TenantAccessException();
            }
        }
    }
}
