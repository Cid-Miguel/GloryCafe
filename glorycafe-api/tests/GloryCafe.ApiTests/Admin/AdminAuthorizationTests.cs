using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;

namespace GloryCafe.ApiTests.Admin;

/// <summary>
/// The authorization surface had zero coverage before GC-007. These
/// tests assert it over HTTP, through the real JWT middleware — which is
/// also what makes the .NET 10 upgrade in Phase 2 safe, since the risk
/// there is the JwtSecurityTokenHandler / MapInboundClaims interaction.
/// </summary>
public class AdminAuthorizationTests : ApiTestBase
{
    public AdminAuthorizationTests(GloryCafeApiFixture fixture) : base(fixture) { }

    /// <summary>
    /// Verbs match the routes that actually exist: categories and
    /// products expose no admin GET, and routing resolves before
    /// authorization, so a GET there would return 405 and prove nothing.
    /// </summary>
    [Theory]
    [InlineData("GET", "/api/admin/orders")]
    [InlineData("GET", "/api/admin/orders/1")]
    [InlineData("POST", "/api/admin/categories")]
    [InlineData("PUT", "/api/admin/categories/1")]
    [InlineData("DELETE", "/api/admin/categories/1")]
    [InlineData("POST", "/api/admin/products")]
    [InlineData("PUT", "/api/admin/products/1")]
    [InlineData("DELETE", "/api/admin/products/1")]
    [InlineData("PATCH", "/api/admin/orders/1/status")]
    public async Task Admin_endpoint_without_token_is_unauthorized(string verb, string path)
    {
        using var client = CreateClient();

        using var request = new HttpRequestMessage(new HttpMethod(verb), path)
        {
            Content = JsonContent.Create(new { }),
        };

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Admin_endpoint_with_garbage_token_is_unauthorized()
    {
        using var client = CreateClient();
        Authorize(client, "not-a-real-jwt");

        var response = await client.GetAsync("/api/admin/orders");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// S1: the seeded admin still holds a temporary password, so its
    /// token must not open any admin endpoint — the React guard is not
    /// the enforcement point.
    /// </summary>
    [Fact]
    public async Task Temporary_password_token_is_forbidden_on_admin_endpoints()
    {
        using var client = CreateClient();

        var session = await LoginAsync(
            client,
            GloryCafeApiFixture.AdminEmail,
            GloryCafeApiFixture.AdminSeedPassword);

        Assert.True(session.MustChangePassword);

        Authorize(client, session.AccessToken);

        var response = await client.GetAsync("/api/admin/orders");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    /// <summary>
    /// The one admin action a temporary-password token may perform. It
    /// returns a fresh token, and that token opens the dashboard.
    /// </summary>
    [Fact]
    public async Task Change_password_is_reachable_and_returns_a_working_token()
    {
        using var client = CreateClient();

        // A dedicated admin so the rotation doesn't disturb other tests.
        var email = $"rotate-{Guid.NewGuid():N}@apitests.local";
        const string seedPassword = "Initial-Password-1";
        const string newPassword = "Rotated-Password-9";

        await SeedAdminAsync(email, seedPassword);

        var initial = await LoginAsync(client, email, seedPassword);
        Assert.True(initial.MustChangePassword);

        Authorize(client, initial.AccessToken);

        var rotation = await client.PostAsJsonAsync(
            "/api/admin/auth/change-password",
            new
            {
                currentPassword = seedPassword,
                newPassword,
                confirmPassword = newPassword,
            });

        Assert.Equal(HttpStatusCode.OK, rotation.StatusCode);

        var rotated = (await rotation.Content.ReadFromJsonAsync<LoginResponse>(Json))!;
        Assert.False(rotated.MustChangePassword);
        Assert.NotEqual(initial.AccessToken, rotated.AccessToken);

        // The pre-rotation token is still refused...
        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await client.GetAsync("/api/admin/orders")).StatusCode);

        // ...and the fresh one works.
        Authorize(client, rotated.AccessToken);
        Assert.Equal(
            HttpStatusCode.OK,
            (await client.GetAsync("/api/admin/orders")).StatusCode);
    }

    private async Task SeedAdminAsync(string email, string password)
    {
        var hasher = GetService<Application.Common.Interfaces.IPasswordHasher>();

        await WriteAsync(db =>
        {
            db.AdminUsers.Add(new Domain.Entities.AdminUser
            {
                Email = email.ToLowerInvariant(),
                DisplayName = "Rotation Test Admin",
                PasswordHash = hasher.Hash(password),
                MustChangePassword = true,
                CreatedAt = DateTime.UtcNow,
            });
            return Task.CompletedTask;
        });
    }
}
