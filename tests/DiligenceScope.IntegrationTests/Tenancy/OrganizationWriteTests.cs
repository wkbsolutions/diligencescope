using DiligenceScope.Core.Organizations;
using DiligenceScope.Infrastructure.Tenancy;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.IntegrationTests.Tenancy;

/// <summary>
/// The organization itself: created only while bootstrapping a registration (H7), changed only by its own tenant,
/// never deleted (decision N21, ADR 0002 sections 4 and 5).
/// </summary>
public class OrganizationWriteTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task MigrationsAreAllApplied()
    {
        await using var db = fixture.NoTenant();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.Contains(await db.Database.GetAppliedMigrationsAsync(Ct), m => m.EndsWith("_Initial", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BootstrapCreatesTheOrganizationAndOwner()
    {
        var userId = await fixture.CreateUserAsync();
        var orgId = await fixture.CreateOrganizationAsync(userId, "New Org");

        await using var db = fixture.As(userId, orgId);
        var membership = await db.Memberships.AsNoTracking().SingleAsync(Ct);
        Assert.Equal((userId, orgId, MembershipRole.Owner), (membership.UserId, membership.OrgId, membership.Role));
        Assert.Equal("New Org", (await db.Organizations.AsNoTracking().SingleAsync(Ct)).Name);
    }

    [Fact]
    public async Task BootstrapMustAddTheOrganizationItNames()
    {
        var userId = await fixture.CreateUserAsync();
        var tenant = new TenantContext();
        ((ITenantBootstrap)tenant).Begin(Guid.CreateVersion7());

        await using var db = fixture.Database.NewContext(tenant);
        db.Memberships.Add(new Membership(userId, MembershipRole.Owner, DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task AnOrganizationCanOnlyBeAddedWhileBootstrapping()
    {
        var userId = await fixture.CreateUserAsync();
        var orgId = await fixture.CreateOrganizationAsync(userId);

        await using var db = fixture.As(userId, orgId);
        db.Organizations.Add(new Organization("Second org", DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task EvenTheTenantsOwnIdCantBeAddedOutsideBootstrapping()
    {
        var userId = await fixture.CreateUserAsync();
        var orgId = await fixture.CreateOrganizationAsync(userId);

        await using var db = fixture.As(userId, orgId);
        var copy = new Organization("Same id", DateTimeOffset.UtcNow);
        db.Organizations.Add(copy);
        db.Entry(copy).Property(o => o.Id).CurrentValue = orgId;

        // Refused by the tenancy check before the database sees a duplicate key.
        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task AnOrganizationCanBeChangedOnlyByItsOwnTenant()
    {
        var userA = await fixture.CreateUserAsync();
        var orgA = await fixture.CreateOrganizationAsync(userA, "Org A");
        var userB = await fixture.CreateUserAsync();
        var orgB = await fixture.CreateOrganizationAsync(userB, "Org B");

        Organization copyOfA;
        await using (var db = fixture.As(userA, orgA))
        {
            copyOfA = await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == orgA, Ct);
            var own = await db.Organizations.SingleAsync(o => o.Id == orgA, Ct);
            db.Entry(own).Property(o => o.Name).CurrentValue = "Org A renamed";
            await db.SaveChangesAsync(Ct); // its own tenant: allowed
        }

        await using (var db = fixture.As(userB, orgB))
        {
            db.Organizations.Attach(copyOfA);
            db.Entry(copyOfA).Property(o => o.Name).CurrentValue = "Renamed by B";
            await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
        }

        await using (var db = fixture.As(userA, orgA))
        {
            Assert.Equal("Org A renamed", (await db.Organizations.AsNoTracking().SingleAsync(o => o.Id == orgA, Ct)).Name);
        }
    }

    [Fact]
    public async Task AnOrganizationIsNeverDeleted()
    {
        var userId = await fixture.CreateUserAsync();
        var orgId = await fixture.CreateOrganizationAsync(userId);

        await using var db = fixture.As(userId, orgId);
        db.Organizations.Remove(await db.Organizations.SingleAsync(o => o.Id == orgId, Ct));

        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
