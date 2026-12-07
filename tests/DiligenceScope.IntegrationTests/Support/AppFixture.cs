using DiligenceScope.Infrastructure.Identity;
using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>The whole app on a database of its own, for one test class.</summary>
public sealed class AppFixture(PostgresContainer postgres) : IAsyncLifetime
{
    public AppFactory App { get; private set; } = null!;

    public TestDatabase Database { get; private set; } = null!;

    public PostgresContainer Postgres => postgres;

    public async ValueTask InitializeAsync()
    {
        Database = await TestDatabase.CreateAsync(postgres);
        App = new AppFactory(Database);
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await Database.DisposeAsync();
    }

    /// <summary>The user with this email (users aren't tenant-owned, so no tenant is needed).</summary>
    public async Task<ApplicationUser?> FindUserAsync(string email)
    {
        await using var db = Database.NewContext(new TenantContext());
        var normalized = email.ToUpperInvariant();
        return await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.NormalizedEmail == normalized);
    }

    public async Task<int> CountUsersAsync()
    {
        await using var db = Database.NewContext(new TenantContext());
        return await db.Users.CountAsync();
    }

    /// <summary>A context as the given user, in the organization of their (single) membership.</summary>
    public async Task<AppDbContext> AsUserAsync(string email)
    {
        var user = await FindUserAsync(email) ?? throw new InvalidOperationException($"No user {email}.");
        var lookup = new TenantContext();
        lookup.SetUser(user.Id);
        Guid orgId;
        await using (var db = Database.NewContext(lookup))
        {
            orgId = await db.Memberships.Where(m => m.UserId == user.Id).Select(m => m.OrgId).SingleAsync();
        }

        var tenant = new TenantContext();
        tenant.SetUser(user.Id);
        tenant.SetOrganization(orgId);
        return Database.NewContext(tenant);
    }
}
