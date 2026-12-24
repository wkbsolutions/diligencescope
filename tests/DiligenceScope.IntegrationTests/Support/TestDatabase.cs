using DiligenceScope.Infrastructure.Persistence;
using DiligenceScope.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>
/// A database of its own for one test class, created in the shared container and migrated with the app's
/// migrations, then dropped (test databases are isolated).
/// </summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly string _adminConnectionString;

    private TestDatabase(string adminConnectionString, string name)
    {
        _adminConnectionString = adminConnectionString;
        Name = name;
        ConnectionString = new NpgsqlConnectionStringBuilder(adminConnectionString) { Database = name }.ConnectionString;
    }

    public string Name { get; }

    public string ConnectionString { get; }

    public static async Task<TestDatabase> CreateAsync(PostgresContainer container)
    {
        var name = "t_" + Guid.NewGuid().ToString("N");
        var database = new TestDatabase(container.AdminConnectionString, name);

        await using (var admin = new NpgsqlConnection(container.AdminConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin); // name is generated above, not input
            await create.ExecuteNonQueryAsync();
        }

        await using var db = database.NewContext(new TenantContext());
        await db.Database.MigrateAsync();
        return database;
    }

    /// <summary>A context for direct data tests, with the given tenant context, logging to
    /// <paramref name="loggerFactory"/> and running <paramref name="interceptors"/> when given. Audit rows get
    /// <see cref="TestRequestInfo.ClientIp"/>.</summary>
    public AppDbContext NewContext(
        TenantContext tenant,
        TimeProvider? timeProvider = null,
        ILoggerFactory? loggerFactory = null,
        params IInterceptor[] interceptors)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString);
        if (loggerFactory is not null)
        {
            options.UseLoggerFactory(loggerFactory);
        }

        if (interceptors.Length > 0)
        {
            options.AddInterceptors(interceptors);
        }

        return new AppDbContext(options.Options, tenant, timeProvider ?? TimeProvider.System, new TestRequestInfo());
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{Name}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }
}
