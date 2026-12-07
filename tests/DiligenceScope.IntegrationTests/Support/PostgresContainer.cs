using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(DiligenceScope.IntegrationTests.Support.PostgresContainer))]

namespace DiligenceScope.IntegrationTests.Support;

/// <summary>
/// One Postgres container per test assembly (decision N11), the same image as docker-compose (H8d). Each test class
/// creates its own database in it (<see cref="TestDatabase"/>). Without Docker the tests fail with this message; they
/// never skip (CLAUDE.md section 7c, decision H2).
/// </summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    public const string Image = "postgres:18";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder(Image).Build();

    /// <summary>Connection string for the server's maintenance database.</summary>
    public string AdminConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        try
        {
            await _container.StartAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidOperationException(
                "Integration and E2E tests need Docker, and it isn't available. Start Docker Desktop (or another " +
                "Docker engine) and run the tests again. These tests fail rather than skip without it " +
                "(CLAUDE.md section 7c).",
                ex);
        }
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
