using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>
/// While <see cref="Armed"/>, points every INSERT into <paramref name="table"/> at a table that doesn't exist, so
/// Postgres rejects the statement. The rest of the batch (for example the UPDATE of a soft delete) is sent and runs
/// first, so a passing test shows the database rolled it back, not that nothing was sent. Test-only: no trigger and
/// no production code is involved.
/// </summary>
public sealed class FailingInsert(string table) : DbCommandInterceptor
{
    public bool Armed { get; set; } = true;

    /// <summary>How many commands were changed: proves the failure came from here.</summary>
    public int Hits { get; private set; }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Break(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Break(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Break(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Break(command);
        return ValueTask.FromResult(result);
    }

    private void Break(DbCommand command)
    {
        var insert = $"INSERT INTO \"{table}\"";
        if (Armed && command.CommandText.Contains(insert, StringComparison.Ordinal))
        {
            command.CommandText = command.CommandText.Replace(
                insert, $"INSERT INTO \"{table}_does_not_exist\"", StringComparison.Ordinal);
            Hits++;
        }
    }
}
