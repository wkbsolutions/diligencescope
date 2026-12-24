using DiligenceScope.Core.Engagements;
using DiligenceScope.Infrastructure.Tenancy;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DiligenceScope.IntegrationTests.Tenancy;

/// <summary>
/// An Org B user can't list, read, edit or delete Org A's data, including by guessing IDs; and
/// SaveChanges throws when an entity's OrgId doesn't match the tenant (ADR 0002 sections 3 and 4).
/// </summary>
public sealed class TenantIsolationTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private Guid _userA;
    private Guid _orgA;
    private Guid _userB;
    private Guid _orgB;
    private Guid _engagementA;

    public async ValueTask InitializeAsync()
    {
        _userA = await fixture.CreateUserAsync();
        _orgA = await fixture.CreateOrganizationAsync(_userA, "Org A");
        _userB = await fixture.CreateUserAsync();
        _orgB = await fixture.CreateOrganizationAsync(_userB, "Org B");

        await using var db = fixture.As(_userA, _orgA);
        var engagement = new Engagement("Client of A");
        db.Engagements.Add(engagement);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        _engagementA = engagement.Id;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task NewEntitiesGetTheTenantsOrgId()
    {
        await using var db = fixture.As(_userA, _orgA);
        var stored = await db.Engagements.AsNoTracking().SingleAsync(e => e.Id == _engagementA, Ct);
        Assert.Equal(_orgA, stored.OrgId);
    }

    [Fact]
    public async Task OrgBCannotListOrgAsEngagements()
    {
        await using var db = fixture.As(_userB, _orgB);
        Assert.DoesNotContain(await db.Engagements.AsNoTracking().ToListAsync(Ct), e => e.Id == _engagementA);
    }

    [Fact]
    public async Task OrgBCannotReadOrgAsEngagementByItsId()
    {
        await using var db = fixture.As(_userB, _orgB);
        Assert.Null(await db.Engagements.FindAsync([_engagementA], Ct));
        Assert.Null(await db.Engagements.FirstOrDefaultAsync(e => e.Id == _engagementA, Ct));
        Assert.Equal(0, await db.Engagements.CountAsync(e => e.Id == _engagementA, Ct));
    }

    [Fact]
    public async Task OrgBCannotEditOrgAsEngagement()
    {
        var copy = await LoadAsOrgA();
        await using (var db = fixture.As(_userB, _orgB))
        {
            db.Engagements.Attach(copy);
            db.Entry(copy).Property(e => e.ClientName).CurrentValue = "Changed by B";
            await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
        }

        Assert.Equal("Client of A", (await LoadAsOrgA()).ClientName);
    }

    [Fact]
    public async Task OrgBCannotDeleteOrgAsEngagement()
    {
        var copy = await LoadAsOrgA();
        await using (var db = fixture.As(_userB, _orgB))
        {
            db.Engagements.Remove(copy);
            await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
        }

        Assert.False((await LoadAsOrgA()).IsDeleted);
    }

    // The forged tests below differ from the two above: the attached copy claims to belong to Org B already, so the
    // change tracker sees nothing wrong. Only the OrgId check in the UPDATE or DELETE itself can stop the write.
    [Fact]
    public async Task OrgBCannotEditOrgAsEngagementByForgingItsOrgId()
    {
        var forged = await LoadAsOrgA();
        await using (var db = fixture.As(_userB, _orgB))
        {
            var entry = db.Entry(forged);
            entry.Property(e => e.OrgId).CurrentValue = _orgB;
            entry.Property(e => e.ClientName).CurrentValue = "Changed by B";
            entry.State = EntityState.Modified;
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));
        }

        var stored = await LoadAsOrgA();
        Assert.Equal((_orgA, "Client of A"), (stored.OrgId, stored.ClientName));
    }

    // Nothing in the app catches the exception, so the log entry is what an operator sees of the attempt.
    [Fact]
    public async Task AForgedWriteIsLoggedAtErrorWithItsException()
    {
        var forged = await LoadAsOrgA();
        using var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        DbUpdateConcurrencyException thrown;
        await using (var db = fixture.As(_userB, _orgB, loggerFactory: loggerFactory))
        {
            var entry = db.Entry(forged);
            entry.Property(e => e.OrgId).CurrentValue = _orgB;
            entry.Property(e => e.ClientName).CurrentValue = "Changed by B";
            entry.State = EntityState.Modified;
            thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));
        }

        // EF Core writes the exception into the message text; it doesn't pass the exception object to the logger.
        Assert.Contains(logs.Entries, e =>
            e.Level == LogLevel.Error
            && e.EventId.Id == CoreEventId.OptimisticConcurrencyException.Id
            && e.Message.Contains(thrown.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OrgBCannotDeleteOrgAsEngagementByForgingItsOrgId()
    {
        var forged = await LoadAsOrgA();
        await using (var db = fixture.As(_userB, _orgB))
        {
            db.Entry(forged).Property(e => e.OrgId).CurrentValue = _orgB;
            db.Engagements.Remove(forged);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));
        }

        Assert.False((await LoadAsOrgA()).IsDeleted);

        // The delete's AuditEvent (which would claim Org B deleted it) rolled back with it. Counted outside EF Core
        // and its filters, so neither organization's view can hide a row.
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM \"AuditEvents\" WHERE \"EntityId\" = @id", connection);
        count.Parameters.AddWithValue("id", _engagementA);
        Assert.Equal(0L, await count.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task OrgBCannotRemoveOrgAsMembershipByForgingItsOrgId()
    {
        // Memberships are really deleted, not soft-deleted, so this covers the DELETE statement.
        Core.Organizations.Membership forged;
        await using (var db = fixture.As(_userA, _orgA))
        {
            forged = await db.Memberships.AsNoTracking().SingleAsync(m => m.UserId == _userA, Ct);
        }

        await using (var db = fixture.As(_userB, _orgB))
        {
            db.Entry(forged).Property(m => m.OrgId).CurrentValue = _orgB;
            db.Memberships.Remove(forged);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));
        }

        await using (var db = fixture.As(_userA, _orgA))
        {
            Assert.True(await db.Memberships.AnyAsync(m => m.UserId == _userA && m.OrgId == _orgA, Ct));
        }
    }

    [Fact]
    public async Task OrgACannotMoveAnEngagementToOrgB()
    {
        await using (var db = fixture.As(_userA, _orgA))
        {
            var engagement = await db.Engagements.SingleAsync(e => e.Id == _engagementA, Ct);
            db.Entry(engagement).Property(e => e.OrgId).CurrentValue = _orgB;
            await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
        }

        Assert.Equal(_orgA, (await LoadAsOrgA()).OrgId);
    }

    [Fact]
    public async Task AddingAnEntityWithAnotherOrgIdThrows()
    {
        await using var db = fixture.As(_userA, _orgA);
        var engagement = new Engagement("Planted in B");
        db.Engagements.Add(engagement);
        db.Entry(engagement).Property(e => e.OrgId).CurrentValue = _orgB;

        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task WithNoTenantNothingIsVisibleOrWritable()
    {
        await using var db = fixture.NoTenant();

        Assert.Empty(await db.Engagements.AsNoTracking().ToListAsync(Ct));
        Assert.Empty(await db.Memberships.AsNoTracking().ToListAsync(Ct));
        Assert.Empty(await db.Organizations.AsNoTracking().ToListAsync(Ct));

        db.Engagements.Add(new Engagement("No tenant"));
        await Assert.ThrowsAsync<TenantIsolationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task MembersSeeOnlyTheirOrganizationsAndMemberships()
    {
        await using var db = fixture.As(_userB, _orgB);

        var organizations = await db.Organizations.AsNoTracking().Select(o => o.Id).ToListAsync(Ct);
        var memberships = await db.Memberships.AsNoTracking().ToListAsync(Ct);

        Assert.Equal([_orgB], organizations);
        Assert.All(memberships, m => Assert.Equal(_orgB, m.OrgId));
        Assert.NotEmpty(memberships);
    }

    [Fact]
    public void TheSynchronousSaveIsCheckedToo()
    {
        using var db = fixture.As(_userA, _orgA);
        var engagement = new Engagement("Planted in B, synchronously");
        db.Engagements.Add(engagement);
        db.Entry(engagement).Property(e => e.OrgId).CurrentValue = _orgB;

        Assert.Throws<TenantIsolationException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task AMemberOfTwoOrganizationsSeesBothButOnlyTheCurrentOnesMembers()
    {
        // Org A's owner adds B's user as an Advisor in Org A.
        await using (var db = fixture.As(_userA, _orgA))
        {
            db.Memberships.Add(new Core.Organizations.Membership(_userB, Core.Organizations.MembershipRole.Advisor, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync(Ct);
        }

        // Signed in to Org B, user B sees both organizations they belong to, and their own memberships everywhere,
        // but not Org A's other members (ADR 0002 section 3).
        await using (var db = fixture.As(_userB, _orgB))
        {
            var organizations = await db.Organizations.AsNoTracking().Select(o => o.Id).ToListAsync(Ct);
            Assert.Equal(new[] { _orgA, _orgB }.Order(), organizations.Order());

            var memberships = await db.Memberships.AsNoTracking().ToListAsync(Ct);
            Assert.Contains(memberships, m => m.OrgId == _orgA && m.UserId == _userB);
            Assert.DoesNotContain(memberships, m => m.OrgId == _orgA && m.UserId == _userA);

            Assert.DoesNotContain(await db.Engagements.AsNoTracking().ToListAsync(Ct), e => e.Id == _engagementA);
        }
    }

    private async Task<Engagement> LoadAsOrgA()
    {
        await using var db = fixture.As(_userA, _orgA);
        return await db.Engagements.AsNoTracking().SingleAsync(e => e.Id == _engagementA, Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
