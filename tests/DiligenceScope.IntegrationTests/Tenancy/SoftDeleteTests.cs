using DiligenceScope.Core.Engagements;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DiligenceScope.IntegrationTests.Tenancy;

/// <summary>
/// A deleted Engagement disappears from lists and direct lookups but stays in the database, with who deleted it and
/// when (CLAUDE.md 1a, decision N6).
/// </summary>
public class SoftDeleteTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task RemoveHidesTheRowButKeepsIt()
    {
        var userId = await fixture.CreateUserAsync();
        var orgId = await fixture.CreateOrganizationAsync(userId);
        var clock = new TestClock();
        var engagement = new Engagement("To be deleted");

        await using (var db = fixture.As(userId, orgId, clock))
        {
            db.Engagements.Add(engagement);
            await db.SaveChangesAsync(Ct);
            db.Engagements.Remove(engagement);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = fixture.As(userId, orgId))
        {
            Assert.DoesNotContain(await db.Engagements.AsNoTracking().ToListAsync(Ct), e => e.Id == engagement.Id);
            Assert.Null(await db.Engagements.FindAsync([engagement.Id], Ct));
            Assert.Null(await db.Engagements.FirstOrDefaultAsync(e => e.Id == engagement.Id, Ct));
        }

        // Outside EF Core and its filters: a parameterized query on a separate connection (test-only).
        await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT \"IsDeleted\", \"DeletedByUserId\", \"DeletedAtUtc\" FROM \"Engagements\" WHERE \"Id\" = @id",
            connection);
        command.Parameters.AddWithValue("id", engagement.Id);
        await using var reader = await command.ExecuteReaderAsync(Ct);

        Assert.True(await reader.ReadAsync(Ct), "The deleted row is still in the table.");
        Assert.True(reader.GetBoolean(0));
        Assert.Equal(userId, reader.GetGuid(1));
        Assert.Equal(clock.GetUtcNow().ToUnixTimeSeconds(), reader.GetFieldValue<DateTimeOffset>(2).ToUnixTimeSeconds());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
