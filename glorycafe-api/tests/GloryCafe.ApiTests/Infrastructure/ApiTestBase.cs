using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GloryCafe.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Infrastructure;

/// <summary>
/// Shared helpers for tests that drive the app over HTTP. Everything here
/// goes through the real pipeline — no handler is ever invoked directly.
/// </summary>
[Collection(ApiTestCollection.Name)]
public abstract class ApiTestBase
{
    protected ApiTestBase(GloryCafeApiFixture fixture) => Fixture = fixture;

    protected GloryCafeApiFixture Fixture { get; }

    protected static JsonSerializerOptions Json { get; } = CreateJsonOptions();

    protected HttpClient CreateClient() => Fixture.Factory.CreateClient();

    /// <summary>Resolves a service from the running app's own container.</summary>
    protected T GetService<T>() where T : notnull
    {
        using var scope = Fixture.Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<T>();
    }

    protected async Task<TResult> QueryAsync<TResult>(
        Func<ApplicationDbContext, Task<TResult>> query)
    {
        using var scope = Fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await query(db);
    }

    protected async Task WriteAsync(Func<ApplicationDbContext, Task> write)
    {
        using var scope = Fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await write(db);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Logs in over HTTP and returns the session. The seeded admin starts
    /// with MustChangePassword=true, so this token is deliberately the
    /// "temporary password" token used by the 403 test.
    /// </summary>
    protected async Task<LoginResponse> LoginAsync(
        HttpClient client,
        string email,
        string password)
    {
        var response = await client.PostAsJsonAsync(
            "/api/admin/auth/login",
            new { email, password });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<LoginResponse>(Json))!;
    }

    protected static void Authorize(HttpClient client, string accessToken) =>
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", accessToken);

    /// <summary>
    /// A client carrying a token that can actually reach admin endpoints.
    ///
    /// The seeded admin cannot: it starts with MustChangePassword, and the
    /// S1 filter refuses every admin route but the rotation itself. So this
    /// seeds a fresh admin already past that gate — a dedicated one per
    /// call, so a test that changes state cannot disturb another.
    /// </summary>
    protected async Task<HttpClient> CreateAdminClientAsync(
        HttpClient? client = null)
    {
        var email = $"admin-{Guid.NewGuid():N}@apitests.local";
        const string password = "Full-Privilege-1";

        var hasher = GetService<Application.Common.Interfaces.IPasswordHasher>();

        await WriteAsync(db =>
        {
            db.AdminUsers.Add(new Domain.Entities.AdminUser
            {
                Email = email,
                DisplayName = "Api Tests Admin",
                PasswordHash = hasher.Hash(password),
                MustChangePassword = false,
                CreatedAt = DateTime.UtcNow,
            });
            return Task.CompletedTask;
        });

        client ??= CreateClient();

        var session = await LoginAsync(client, email, password);
        Assert.False(
            session.MustChangePassword,
            "This helper exists to hand back a full-privilege token.");

        Authorize(client, session.AccessToken);
        return client;
    }

    /// <summary>
    /// Asserts the status code and, on mismatch, includes the response
    /// body in the failure message — otherwise an unexpected 500 gives
    /// nothing to debug from the test output.
    /// </summary>
    protected static async Task AssertStatusAsync(
        System.Net.HttpStatusCode expected,
        HttpResponseMessage response)
    {
        if (response.StatusCode == expected)
            return;

        var body = await response.Content.ReadAsStringAsync();
        Assert.Fail(
            $"Expected {(int)expected} {expected} but got {(int)response.StatusCode} " +
            $"{response.StatusCode}.\nBody: {body}");
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    protected record LoginResponse(
        string AccessToken,
        DateTime ExpiresAtUtc,
        string DisplayName,
        bool MustChangePassword);
}
