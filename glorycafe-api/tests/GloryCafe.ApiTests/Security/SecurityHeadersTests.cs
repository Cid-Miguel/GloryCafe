using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Security;

/// <summary>
/// The response headers a browser relies on, asserted on the paths that
/// actually strip them. A success response is the easy case and was never
/// the bug; the error paths are the ones worth a test. (GC-007 · S10, S11)
/// </summary>
public class SecurityHeadersTests : ApiTestBase
{
    public SecurityHeadersTests(GloryCafeApiFixture fixture) : base(fixture) { }

    /// <summary>
    /// Every header the middleware sets. Listing them all means adding one
    /// without covering it on the error paths is a compile-time-obvious
    /// omission rather than a silent one.
    /// </summary>
    private static readonly (string Name, string Value)[] ExpectedHeaders =
    [
        ("X-Content-Type-Options", "nosniff"),
        ("X-Frame-Options", "DENY"),
        ("Referrer-Policy", "strict-origin-when-cross-origin"),
        ("Permissions-Policy", "camera=(), microphone=(), geolocation=()"),
        ("Cross-Origin-Opener-Policy", "same-origin"),
        ("Cross-Origin-Resource-Policy", "same-origin"),
        ("Content-Security-Policy", "default-src 'none'; frame-ancestors 'none'; base-uri 'none'"),
    ];

    private static void AssertSecured(HttpResponseMessage response)
    {
        foreach (var (name, expected) in ExpectedHeaders)
        {
            Assert.True(
                response.Headers.TryGetValues(name, out var values),
                $"{name} is missing from a {(int)response.StatusCode} response.");

            Assert.Equal(expected, Assert.Single(values!));
        }
    }

    /// <summary>An <see cref="IClock"/> that fails, to drive a genuine unhandled exception.</summary>
    private sealed class BrokenClock : IClock
    {
        public DateTime UtcNow => throw new InvalidOperationException("clock failure");

        public DateOnly TodayInBusinessTimeZone => throw new InvalidOperationException("clock failure");

        public DateTime ToBusinessTime(DateTime utc) => throw new InvalidOperationException("clock failure");
    }

    [Fact]
    public async Task Successful_responses_carry_the_security_headers()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/products");

        await AssertStatusAsync(HttpStatusCode.OK, response);
        AssertSecured(response);
    }

    /// <summary>
    /// S11. The exception handler calls <c>Response.Clear()</c> before it
    /// writes ProblemDetails, which discards every header already set on
    /// the response — so a 500 used to be the one response that reached
    /// the browser with no protection at all, which is precisely the
    /// response most likely to be carrying a reflected error body.
    /// </summary>
    [Fact]
    public async Task Server_errors_carry_the_security_headers()
    {
        using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IClock>(new BrokenClock())));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/shop/status");

        await AssertStatusAsync(HttpStatusCode.InternalServerError, response);
        AssertSecured(response);
    }

    /// <summary>Outside Development a 500 must not leak the exception.</summary>
    [Fact]
    public async Task Server_errors_do_not_leak_the_exception()
    {
        using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IClock>(new BrokenClock())));
        using var client = factory.CreateClient();

        var body = await (await client.GetAsync("/api/shop/status")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("clock failure", body);
        Assert.DoesNotContain("InvalidOperationException", body);
    }

    /// <summary>
    /// S10. RFC 9110 §15.5.2 requires every 401 to carry
    /// <c>WWW-Authenticate</c>. The JWT handler adds it on a challenge,
    /// but a rejected login is thrown as an exception and formatted by
    /// GlobalExceptionHandler, which never knew about the requirement.
    /// </summary>
    [Fact]
    public async Task Rejected_login_carries_a_challenge_header()
    {
        using var client = CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/admin/auth/login",
            new { email = GloryCafeApiFixture.AdminEmail, password = "definitely-not-the-password" });

        await AssertStatusAsync(HttpStatusCode.Unauthorized, response);
        Assert.NotEmpty(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.First().Scheme);
    }

    /// <summary>The framework's own challenge path, asserted so a regression is attributable.</summary>
    [Fact]
    public async Task Missing_token_carries_a_challenge_header()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/admin/orders");

        await AssertStatusAsync(HttpStatusCode.Unauthorized, response);
        Assert.NotEmpty(response.Headers.WwwAuthenticate);
    }

    [Fact]
    public async Task Unauthorized_responses_carry_the_security_headers()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/admin/orders");

        await AssertStatusAsync(HttpStatusCode.Unauthorized, response);
        AssertSecured(response);
    }
}
