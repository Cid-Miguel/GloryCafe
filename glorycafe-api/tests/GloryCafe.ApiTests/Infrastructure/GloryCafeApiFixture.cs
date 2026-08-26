using GloryCafe.Application.Common.Shop;
using GloryCafe.Infrastructure.Persistence.Seeding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace GloryCafe.ApiTests.Infrastructure;

/// <summary>
/// Boots the real application (Program.cs, real AddInfrastructure DI,
/// full middleware pipeline) against a disposable PostgreSQL container.
///
/// Configuration is injected through <b>environment variables</b>, not
/// <c>ConfigureAppConfiguration</c>. Program.cs reads
/// <c>Jwt:SigningKey</c> and the connection string during its top-level
/// statements — before WebApplicationFactory's configuration callbacks
/// are applied — so only sources that <c>WebApplication.CreateBuilder</c>
/// reads at construction time (env vars) are visible in time.
///
/// The environment is "Testing", not Development, for two reasons:
///  1. Program.cs layers User Secrets only in Development, and those are
///     added after ours — a developer's local connection string would
///     win and the suite would hit their real database.
///  2. It exercises the S5 gate: startup must NOT migrate or seed
///     outside Development. The fixture therefore calls the production
///     <see cref="DbInitializerExtensions.InitializeDatabaseAsync"/>
///     itself, which both proves the gate holds and still runs the real
///     seeder rather than a test-only shortcut.
/// </summary>
public sealed class GloryCafeApiFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@apitests.local";
    public const string AdminSeedPassword = "Seed-Password-123";
    public const string JwtSigningKey = "api-tests-signing-key-0123456789abcdef";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18")
        .WithDatabase("glorycafe_api_tests")
        .Build();

    private readonly Dictionary<string, string?> _originalEnvironment = new();

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public string ConnectionString => _container.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        ApplyEnvironment(TestEnvironment(ConnectionString));

        Factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                // Trading hours are cleared for the shared host: these
                // tests run against the real system clock, so leaving the
                // cafe's Sunday closure in place would make the whole
                // suite fail one day in seven. PickupWindow reads an empty
                // day list as "hours unknown" and lets orders through.
                //
                // ConfigureTestServices (unlike ConfigureAppConfiguration)
                // runs after the app's own registrations, so this
                // post-configure wins over the binding in AddInfrastructure.
                //
                // Opening-hours behaviour is covered by ShopHoursTests,
                // which builds its own host with hours configured.
                services.Configure<OpeningHoursSettings>(o => o.Days.Clear())));

        // Forces host startup. Outside Development this must not touch
        // the database — the assertion below depends on that.
        _ = Factory.Server;

        await AssertStartupDidNotMigrateAsync();

        // Apply the schema and seed data the way a deployment would:
        // an explicit step, through the production initializer.
        await Factory.Services.InitializeDatabaseAsync();
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
            await Factory.DisposeAsync();

        RestoreEnvironment();

        await _container.DisposeAsync();
    }

    /// <summary>
    /// S5 regression guard: a freshly started app in a non-Development
    /// environment must leave the database untouched, so the migrations
    /// history table does not exist yet.
    /// </summary>
    private async Task AssertStartupDidNotMigrateAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL",
            connection);

        var migrated = (bool)(await command.ExecuteScalarAsync())!;

        Assert.False(
            migrated,
            "Startup migrated the database outside Development — the S5 gate in Program.cs regressed.");
    }

    private static Dictionary<string, string?> TestEnvironment(string connectionString) => new()
    {
        ["ASPNETCORE_ENVIRONMENT"] = "Testing",
        ["ConnectionStrings__DefaultConnection"] = connectionString,
        ["Jwt__SigningKey"] = JwtSigningKey,
        ["AdminSeed__Email"] = AdminEmail,
        ["AdminSeed__Password"] = AdminSeedPassword,
        ["AdminSeed__DisplayName"] = "Api Tests Admin",
        ["Email__Provider"] = "log",
        // Required: outside Development the app refuses to start on a
        // wildcard (S10). TestServer addresses the app as "localhost", so
        // the suite runs against the same host-filtering path production
        // uses rather than around it.
        ["AllowedHosts"] = "localhost",
        // Also required: "Testing" is not Development, so the app refuses
        // to start on the localhost default that appsettings.json ships
        // for a fresh clone. A non-loopback value keeps the suite on the
        // same path a deployment takes.
        ["Storage__PublicBaseUrl"] = "https://images.apitests.local/uploads",
        // Same shape of guard, and BOTH indices are set on purpose: the
        // startup check exists precisely because overriding only index 0
        // leaves index 1 holding a development origin. A fixture that set
        // one would be exercising the bug rather than the fix. (S4 sibling)
        ["Cors__AllowedOrigins__0"] = "https://apitests.local",
        ["Cors__AllowedOrigins__1"] = "https://apitests.local",
        // TestServer exposes no HTTPS endpoint; without this the redirect
        // middleware would 307 every request away from the test client.
        ["ASPNETCORE_HTTPS_PORT"] = null,
        // Every test shares the loopback address, so they all land in one
        // rate-limit partition and the suite would throttle itself. The
        // limiter itself is not what these tests cover — its behaviour
        // behind a real proxy is a deployment gate (S3), tracked in
        // docs/tasks/008-first-deployment.md.
        ["RateLimiting__GlobalPerMinute"] = "100000",
        ["RateLimiting__OrdersPerMinute"] = "100000",
        ["RateLimiting__LoginPerMinute"] = "100000",
    };

    private void ApplyEnvironment(Dictionary<string, string?> values)
    {
        foreach (var (key, value) in values)
        {
            _originalEnvironment[key] = Environment.GetEnvironmentVariable(key);
            Environment.SetEnvironmentVariable(key, value);
        }
    }

    private void RestoreEnvironment()
    {
        foreach (var (key, value) in _originalEnvironment)
            Environment.SetEnvironmentVariable(key, value);

        _originalEnvironment.Clear();
    }
}

/// <summary>
/// One collection = one container + one booted app, and xunit runs every
/// test in it sequentially — which also keeps the per-IP rate limiters
/// (login 5/min) from tripping across parallel tests, and keeps the
/// process-wide environment variables above from racing.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ApiTestCollection : ICollectionFixture<GloryCafeApiFixture>
{
    public const string Name = "GloryCafe API";
}
