using DiligenceScope.Core.Auditing;
using DiligenceScope.Infrastructure.Persistence;

namespace DiligenceScope.Infrastructure.Auditing;

/// <summary>
/// Records account events in a transaction on the request's <see cref="AppDbContext"/>. Identity's user store saves
/// through the same scoped context, so the account change and its events commit or roll back together.
/// </summary>
internal sealed class AccountAuditor(AppDbContext db, TimeProvider timeProvider, IRequestInfo requestInfo)
    : IAccountAuditor, IAccountEvents
{
    public async Task<T> RunAsync<T>(Func<IAccountEvents, Task<T>> change, CancellationToken cancellationToken)
    {
        // Disposing without a commit rolls back. No try/catch: a failure propagates and fails the request.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await change(this);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    async Task IAccountEvents.RecordAsync(Guid userId, string action)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Account events are recorded only inside IAccountAuditor.RunAsync.");
        }

        db.AccountSecurityEvents.Add(
            new AccountSecurityEvent(userId, action, timeProvider.GetUtcNow(), requestInfo.IpAddress));
        await db.SaveChangesAsync();
    }
}
