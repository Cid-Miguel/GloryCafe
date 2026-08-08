using System.Net;
using GloryCafe.ApiTests.Infrastructure;

namespace GloryCafe.ApiTests;

/// <summary>
/// I1. The platform routes traffic on this endpoint, so it has to be
/// reachable without credentials and must not be throttled — the poller
/// hits it every few seconds.
/// </summary>
public class HealthCheckTests : ApiTestBase
{
    public HealthCheckTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Health_is_reachable_anonymously_and_reports_healthy()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/health");

        await AssertStatusAsync(HttpStatusCode.OK, response);
        Assert.Equal("Healthy", (await response.Content.ReadAsStringAsync()).Trim());
    }

    /// <summary>
    /// Anonymous callers must not learn anything about the database from
    /// this endpoint — only whether the instance should receive traffic.
    /// </summary>
    [Fact]
    public async Task Health_reveals_nothing_about_the_infrastructure()
    {
        using var client = CreateClient();

        var body = await (await client.GetAsync("/health")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("Npgsql", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ApplicationDbContext", body, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The global limiter is 100/min per IP. A platform health poller
    /// exceeds that on a busy instance, and throttling it would pull a
    /// healthy instance out of rotation for answering too often.
    /// </summary>
    [Fact]
    public async Task Health_is_exempt_from_rate_limiting()
    {
        using var client = CreateClient();

        for (var i = 0; i < 150; i++)
        {
            var response = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }
}
