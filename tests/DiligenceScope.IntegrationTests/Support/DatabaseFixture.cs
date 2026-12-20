using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.Extensions.Logging;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>A migrated database of its own for a test class that works with <see cref="AppDbContext"/> directly.</summary>
public sealed class DatabaseFixture(PostgresContainer postgres) : IAsyncLifetime
{
    public TestDatabase Database { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Database = await TestDatabase.CreateAsync(postgres);

    public ValueTask DisposeAsync() => Database.DisposeAsync();

    /// <summary>A context with no tenant (nothing tenant-owned is visible or writable).</summary>
    public AppDbContext NoTenant() => Database.NewContext(new TenantContext());

    /// <summary>A context for a signed-in member of <paramref name="orgId"/>, as the middleware would set it.</summary>
    public AppDbContext As(Guid userId, Guid orgId, TimeProvider? timeProvider = null, ILoggerFactory? loggerFactory = null)
    {
        var tenant = new TenantContext();
        tenant.SetUser(userId);
        tenant.SetOrganization(orgId);
        return Database.NewContext(tenant, timeProvider, loggerFactory);
    }

    public async Task<Guid> CreateUserAsync()
    {
        var user = new ApplicationUser { UserName = Accounts.NewEmail() };
        user.Email = user.UserName;
        await using var db = NoTenant();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>Creates an organization with <paramref name="ownerId"/> as its Owner, the way registration
    /// does.</summary>
    public async Task<Guid> CreateOrganizationAsync(Guid ownerId, string name = "Org")
    {
        var tenant = new TenantContext();
        var organization = new Organization(name, DateTimeOffset.UtcNow);
        await using var db = Database.NewContext(tenant);
        db.Organizations.Add(organization);
        ((ITenantBootstrap)tenant).Begin(organization.Id);
        db.Memberships.Add(new Membership(ownerId, MembershipRole.Owner, DateTimeOffset.UtcNow));
        await db.SaveChangesAsync();
        return organization.Id;
    }
}
