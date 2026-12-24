using DiligenceScope.Core.Auditing;
using DiligenceScope.Core.Engagements;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DiligenceScope.IntegrationTests.Tenancy;

/// <summary>
/// Organization events: a soft delete saves its AuditEvent in the same transaction, audit rows can't be changed or
/// deleted, and each organization sees only its own; account events are visible only to their user.
/// </summary>
public class AuditEventTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task ASoftDeleteSavesItsAuditEventWithWhoWhatWhenAndWhere()
    {
        var (userId, orgId) = await NewOwnerAsync();
        var clock = new TestClock();
        var engagement = await AddEngagementAsync(userId, orgId);

        await using (var db = fixture.As(userId, orgId, clock))
        {
            db.Engagements.Remove(await db.Engagements.SingleAsync(e => e.Id == engagement.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = fixture.As(userId, orgId))
        {
            var audit = await db.AuditEvents.AsNoTracking().SingleAsync(a => a.EntityId == engagement.Id, Ct);
            Assert.Equal(
                (orgId, userId, AuditActions.EngagementDeleted, nameof(Engagement), TestRequestInfo.ClientIp),
                (audit.OrgId, audit.UserId, audit.Action, audit.EntityType, audit.IpAddress));
            Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), audit.TimestampUtc.ToUnixTimeSeconds());
        }
    }

    [Fact]
    public async Task IfTheAuditInsertFailsTheDeleteIsRolledBackAndTheSaveThrows()
    {
        var (userId, orgId) = await NewOwnerAsync();
        var engagement = await AddEngagementAsync(userId, orgId);
        var failing = new FailingInsert("AuditEvents");

        await using (var db = fixture.As(userId, orgId, interceptors: failing))
        {
            db.Engagements.Remove(await db.Engagements.SingleAsync(e => e.Id == engagement.Id, Ct));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }

        Assert.Equal(1, failing.Hits);
        Assert.Equal((false, 0), await StoredAsync(engagement.Id));
    }

    [Fact]
    public async Task OrgBCantReadOrgAsAuditEvents()
    {
        var (userA, orgA) = await NewOwnerAsync();
        var (userB, orgB) = await NewOwnerAsync();
        var engagement = await AddEngagementAsync(userA, orgA);
        await using (var db = fixture.As(userA, orgA))
        {
            db.Engagements.Remove(await db.Engagements.SingleAsync(e => e.Id == engagement.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = fixture.As(userB, orgB))
        {
            Assert.DoesNotContain(await db.AuditEvents.AsNoTracking().ToListAsync(Ct), a => a.OrgId == orgA);
            Assert.False(await db.AuditEvents.AnyAsync(a => a.EntityId == engagement.Id, Ct));
        }

        await using (var db = fixture.NoTenant())
        {
            Assert.Empty(await db.AuditEvents.AsNoTracking().ToListAsync(Ct));
        }

        Assert.Equal((true, 1), await StoredAsync(engagement.Id)); // it's there, just not for B
    }

    [Fact]
    public async Task AnAuditEventCantBeChangedOrDeleted()
    {
        var (userId, orgId) = await NewOwnerAsync();
        var engagement = await AddEngagementAsync(userId, orgId);
        await using (var db = fixture.As(userId, orgId))
        {
            db.Engagements.Remove(await db.Engagements.SingleAsync(e => e.Id == engagement.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = fixture.As(userId, orgId))
        {
            var audit = await db.AuditEvents.SingleAsync(a => a.EntityId == engagement.Id, Ct);
            db.Entry(audit).Property(a => a.Action).CurrentValue = AuditActions.EngagementDeleted + "x";
            var changed = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
            Assert.Contains("append-only", changed.Message, StringComparison.Ordinal);
        }

        await using (var db = fixture.As(userId, orgId))
        {
            db.AuditEvents.Remove(await db.AuditEvents.SingleAsync(a => a.EntityId == engagement.Id, Ct));
            var deleted = await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
            Assert.Contains("append-only", deleted.Message, StringComparison.Ordinal);
        }

        Assert.Equal((true, 1), await StoredAsync(engagement.Id));
        await using (var db = fixture.As(userId, orgId))
        {
            Assert.Equal(AuditActions.EngagementDeleted, (await db.AuditEvents.AsNoTracking().SingleAsync(a => a.EntityId == engagement.Id, Ct)).Action);
        }
    }

    [Fact]
    public async Task AnAccountEventCantBeChangedOrDeletedAndOnlyItsUserCanReadIt()
    {
        var (userA, _) = await NewOwnerAsync();
        var (userB, _) = await NewOwnerAsync();
        var accountEvent = new AccountSecurityEvent(userA, AuditActions.SignInSucceeded, DateTimeOffset.UtcNow, null);
        await using (var db = fixture.NoTenant())
        {
            // Written with no tenant, as on the sign-in page.
            db.AccountSecurityEvents.Add(accountEvent);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = fixture.AsUser(userB))
        {
            Assert.Empty(await db.AccountSecurityEvents.AsNoTracking().ToListAsync(Ct));
        }

        await using (var db = fixture.NoTenant())
        {
            Assert.Empty(await db.AccountSecurityEvents.AsNoTracking().ToListAsync(Ct));
        }

        await using (var db = fixture.AsUser(userA))
        {
            var own = await db.AccountSecurityEvents.SingleAsync(Ct);
            Assert.Equal(accountEvent.Id, own.Id);

            db.Entry(own).Property(e => e.Action).CurrentValue = AuditActions.SignInFailed;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }

        await using (var db = fixture.AsUser(userA))
        {
            db.AccountSecurityEvents.Remove(await db.AccountSecurityEvents.SingleAsync(Ct));
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }

        await using (var db = fixture.AsUser(userA))
        {
            Assert.Equal(AuditActions.SignInSucceeded, (await db.AccountSecurityEvents.AsNoTracking().SingleAsync(Ct)).Action);
        }
    }

    private async Task<(Guid UserId, Guid OrgId)> NewOwnerAsync()
    {
        var userId = await fixture.CreateUserAsync();
        return (userId, await fixture.CreateOrganizationAsync(userId));
    }

    private async Task<Engagement> AddEngagementAsync(Guid userId, Guid orgId)
    {
        var engagement = new Engagement("Audited client");
        await using var db = fixture.As(userId, orgId);
        db.Engagements.Add(engagement);
        await db.SaveChangesAsync(Ct);
        return engagement;
    }

    // Outside EF Core and its filters (test-only): is the engagement deleted, and how many audit rows name it?
    private async Task<(bool IsDeleted, long AuditRows)> StoredAsync(Guid engagementId)
    {
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT e.\"IsDeleted\", (SELECT count(*) FROM \"AuditEvents\" a WHERE a.\"EntityId\" = e.\"Id\") FROM \"Engagements\" e WHERE e.\"Id\" = @id",
            connection);
        command.Parameters.AddWithValue("id", engagementId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (reader.GetBoolean(0), reader.GetInt64(1));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
