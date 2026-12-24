namespace DiligenceScope.Core.Auditing;

/// <summary>
/// Records account events in the same database transaction as the account change they describe.
/// </summary>
public interface IAccountAuditor
{
    /// <summary>
    /// Runs <paramref name="change"/> in a transaction and commits it, with every event recorded through the
    /// <see cref="IAccountEvents"/> it is given, when it returns. If it throws, or an event can't be saved, the
    /// transaction is rolled back, so neither the change nor its events are kept, and the exception propagates.
    /// </summary>
    Task<T> RunAsync<T>(Func<IAccountEvents, Task<T>> change, CancellationToken cancellationToken);
}

/// <summary>Records account events inside <see cref="IAccountAuditor.RunAsync{T}"/>.</summary>
public interface IAccountEvents
{
    /// <summary>Saves one event for <paramref name="userId"/>, with the time and the client IP.</summary>
    Task RecordAsync(Guid userId, string action);
}
