using System.Net;
using GloryCafe.ApiTests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GloryCafe.ApiTests.Security;

/// <summary>
/// Host filtering asserted over HTTP. The startup guard in Program.cs is
/// only worth having if the framework behind it behaves the way the guard
/// assumes, so the assumptions are measured here rather than trusted.
/// (GC-007 · S10)
/// </summary>
[Collection(ApiTestCollection.Name)]
public class HostFilteringTests
{
    private const string UnknownHost = "attacker.example.com";

    // ── The framework contract the guard is written against ───────────
    //
    // These run against a bare host with nothing but HostFilteringMiddleware
    // in it, because the app itself now refuses to start on exactly these
    // values — the guard works, which is precisely why it cannot be the
    // vehicle for measuring what it protects against.

    private static async Task<HttpStatusCode> FrameworkStatusAsync(
        string[] allowedHosts,
        string requestHost)
    {
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                    services.Configure<HostFilteringOptions>(o => o.AllowedHosts = allowedHosts))
                .Configure(app =>
                {
                    app.UseHostFiltering();
                    app.Run(context =>
                    {
                        context.Response.StatusCode = (int)HttpStatusCode.OK;
                        return Task.CompletedTask;
                    });
                }))
            .StartAsync();

        using var client = host.GetTestClient();
        client.DefaultRequestHeaders.Host = requestHost;

        return (await client.GetAsync("/")).StatusCode;
    }

    /// <summary>
    /// Why the guard rejects these three. "0.0.0.0" and "[::]" are the
    /// dangerous pair: they read like bind addresses rather than
    /// wildcards, so they are easy to set without realising host
    /// filtering has been turned off. If this test goes red, the
    /// framework changed and the guard's list is stale.
    /// </summary>
    [Theory]
    [InlineData("*")]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    public async Task These_three_values_disable_host_filtering(string wildcard)
    {
        Assert.Equal(HttpStatusCode.OK, await FrameworkStatusAsync([wildcard], UnknownHost));
    }

    /// <summary>
    /// Why the guard rejects surrounding whitespace. Matching is exact, so
    /// a padded entry names a host that can never be reached — an outage
    /// on a configuration that reads as correct.
    /// </summary>
    [Fact]
    public async Task A_padded_entry_does_not_grant_the_host_it_names()
    {
        Assert.Equal(
            HttpStatusCode.BadRequest,
            await FrameworkStatusAsync(["localhost", $" {UnknownHost}"], UnknownHost));

        Assert.Equal(
            HttpStatusCode.OK,
            await FrameworkStatusAsync(["localhost", UnknownHost], UnknownHost));
    }

    /// <summary>A padded wildcard is inert too — it locks down, it does not open up.</summary>
    [Fact]
    public async Task A_padded_wildcard_blocks_rather_than_allows()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await FrameworkStatusAsync([" * "], UnknownHost));
    }

    // ── The real application ──────────────────────────────────────────

    private static async Task<HttpStatusCode> AppStatusForHostAsync(string requestHost)
    {
        var factory = new WebApplicationFactory<Program>();
        try
        {
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Host = requestHost;
            return (await client.GetAsync("/api/shop/status")).StatusCode;
        }
        finally
        {
            try { factory.Dispose(); } catch { /* ignored */ }
        }
    }

    [Fact]
    public async Task The_app_rejects_an_unlisted_host()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await AppStatusForHostAsync(UnknownHost));
    }

    [Fact]
    public async Task The_app_serves_its_configured_host()
    {
        Assert.Equal(HttpStatusCode.OK, await AppStatusForHostAsync("localhost"));
    }
}
