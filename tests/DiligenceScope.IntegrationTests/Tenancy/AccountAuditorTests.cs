using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Auditing;
using DiligenceScope.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace DiligenceScope.IntegrationTests.Tenancy;

/// <summary>The auditor's transaction: events only inside it, committed with the change, rolled back on failure.</summary>
public class AccountAuditorTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    [Fact]
    public async Task AnEventCantBeRecordedOutsideTheTransaction()
    {
        var userId = await fixture.CreateUserAsync();
        await using var db = fixture.NoTenant();
        var auditor = new AccountAuditor(db, TimeProvider.System, new TestRequestInfo());

        // A recorder kept after RunAsync returned has no transaction to write into.
        var kept = await auditor.RunAsync(events => Task.FromResult(events), Ct);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => kept.RecordAsync(userId, AuditActions.SignInSucceeded));

        Assert.Contains("only inside", ex.Message, StringComparison.Ordinal);
        await using var check = fixture.AsUser(userId);
        Assert.Empty(await check.AccountSecurityEvents.AsNoTracking().ToListAsync(Ct));
    }

    [Fact]
    public async Task AnExceptionInTheChangeRollsBackItsEvents()
    {
        var userId = await fixture.CreateUserAsync();
        await using (var db = fixture.NoTenant())
        {
            var auditor = new AccountAuditor(db, TimeProvider.System, new TestRequestInfo());
            await Assert.ThrowsAsync<TimeoutException>(() => auditor.RunAsync<bool>(
                async events =>
                {
                    await events.RecordAsync(userId, AuditActions.PasswordChanged);
                    throw new TimeoutException();
                },
                Ct));
        }

        await using var check = fixture.AsUser(userId);
        Assert.Empty(await check.AccountSecurityEvents.AsNoTracking().ToListAsync(Ct));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
