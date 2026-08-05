using GloryCafe.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GloryCafe.IntegrationTests.Infrastructure;

/// <summary>
/// Owns the disposable PostgreSQL container shared by the whole integration
/// suite: starts it, applies the EF Core migrations once, and resets
/// application data between tests.
///
/// The suite never touches a developer's local PostgreSQL server — the
/// container listens on a random port assigned by Docker.
/// </summary>
public sealed class PostgresTestDatabase : IAsyncLifetime
{
    /// <summary>Checked before every reset — see <see cref="ResetAsync"/>.</summary>
    private const string DatabaseName = "glorycafe_integration_tests";

    /// <summary>
    /// Written into the container once the migrations succeed. Cleanup refuses
    /// to run against any database that does not carry this marker, so a
    /// misdirected connection string can never truncate a real database.
    /// </summary>
    private const string SafetyMarkerTable = "__glorycafe_integration_test_marker";

    // The image matches the production major version. Credentials are
    // deliberately left to the Testcontainers throwaway defaults so that no
    // password is written into the repository.
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18")
        .WithDatabase(DatabaseName)
        .Build();

    private string? _truncateAllTablesSql;

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using var context = CreateDbContext();

        // Migrations only. The production DbInitializer also seeds an admin
        // user and a catalog, which would leak shared state into every test.
        await context.Database.MigrateAsync();

        _truncateAllTablesSql = BuildTruncateStatement(context);

        await context.Database.ExecuteSqlRawAsync(
            $"CREATE TABLE IF NOT EXISTS {SafetyMarkerTable} " +
            "(created_at timestamptz NOT NULL DEFAULT now())");
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    public ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(ConnectionString)
            .Options;

        return new ApplicationDbContext(options);
    }

    /// <summary>
    /// Empties every mapped table so each test starts from a known state.
    /// Refuses to run unless the connected database is the disposable one
    /// provisioned by this fixture.
    /// </summary>
    public async Task ResetAsync()
    {
        if (string.IsNullOrEmpty(_truncateAllTablesSql))
            throw new InvalidOperationException(
                $"{nameof(PostgresTestDatabase)} has not been initialized — refusing to reset anything.");

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        await GuardAgainstNonTestDatabaseAsync(connection);

        await using var truncate = new NpgsqlCommand(_truncateAllTablesSql, connection);
        await truncate.ExecuteNonQueryAsync();
    }

    private static async Task GuardAgainstNonTestDatabaseAsync(NpgsqlConnection connection)
    {
        await using var command = new NpgsqlCommand(
            $"SELECT current_database(), to_regclass('public.{SafetyMarkerTable}') IS NOT NULL",
            connection);

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            throw new InvalidOperationException(
                "Could not identify the connected database — refusing to reset it.");

        var databaseName = reader.GetString(0);
        var hasMarker = reader.GetBoolean(1);

        if (databaseName != DatabaseName || !hasMarker)
            throw new InvalidOperationException(
                $"Refusing to reset database '{databaseName}': it is not the disposable " +
                $"integration-test database provisioned by {nameof(PostgresTestDatabase)}.");
    }

    /// <summary>
    /// Derives the cleanup statement from the EF Core model rather than a
    /// hard-coded list, so a future entity cannot be silently left behind.
    /// The migrations-history table is not part of the model and therefore
    /// survives, which is what lets the container be reused across tests.
    /// </summary>
    private static string BuildTruncateStatement(ApplicationDbContext context)
    {
        var tables = context.Model.GetEntityTypes()
            .Select(entity => new
            {
                Schema = entity.GetSchema() ?? "public",
                Table = entity.GetTableName(),
            })
            .Where(table => !string.IsNullOrWhiteSpace(table.Table))
            .Select(table => $"\"{table.Schema}\".\"{table.Table}\"")
            .Distinct()
            .ToArray();

        if (tables.Length == 0)
            throw new InvalidOperationException(
                "No mapped tables found — refusing to build a cleanup statement.");

        // RESTART IDENTITY keeps generated ids predictable per test; CASCADE
        // lets a single statement cover the orders → order_items foreign key.
        return $"TRUNCATE TABLE {string.Join(", ", tables)} RESTART IDENTITY CASCADE";
    }
}
