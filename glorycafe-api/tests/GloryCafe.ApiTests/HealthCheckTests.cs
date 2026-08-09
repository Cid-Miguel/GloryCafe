using System.Net;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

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
    /// A runtime image without tzdata starts cleanly, connects to
    /// PostgreSQL cleanly, and reports Healthy — while every order, pickup
    /// window and confirmation email fails, because all of them read the
    /// clock. The database check alone said the instance was fine and the
    /// platform kept sending it traffic. This is what makes that
    /// deployment fail to go green instead.
    ///
    /// A broken clock rather than a broken timezone database, because the
    /// developer machine and CI both have tzdata and neither can reproduce
    /// the real cause. The failure mode is what matters here.
    /// </summary>
    [Fact]
    public async Task Health_is_unhealthy_when_the_business_clock_fails()
    {
        using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IClock>(new UnresolvableTimeZoneClock())));
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", (await response.Content.ReadAsStringAsync()).Trim());
    }

    private sealed class UnresolvableTimeZoneClock : IClock
    {
        private static Exception Missing() =>
            new TimeZoneNotFoundException("The time zone ID 'Australia/Brisbane' was not found on the local computer.");

        public DateTime UtcNow => throw Missing();

        public DateOnly TodayInBusinessTimeZone => throw Missing();

        public DateTime ToBusinessTime(DateTime utc) => throw Missing();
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
