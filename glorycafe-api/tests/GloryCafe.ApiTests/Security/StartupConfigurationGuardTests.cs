using GloryCafe.ApiTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GloryCafe.ApiTests.Security;

/// <summary>
/// The startup guards, asserted by actually tripping them. A guard that
/// quietly stops guarding is worse than no guard, and starting the app is
/// the only thing that proves it still fires. (GC-007 · S10)
///
/// These live in the API collection, which xunit runs sequentially,
/// because they mutate process-wide environment variables that every
/// other test's host also reads.
/// </summary>
[Collection(ApiTestCollection.Name)]
public class StartupConfigurationGuardTests
{
    /// <summary>
    /// Builds a host with one configuration variable overridden and
    /// returns whatever startup threw, or null if it came up.
    /// </summary>
    private static Exception? StartupFailureWith(string variable, string? value)
    {
        var original = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, value);

        var factory = new WebApplicationFactory<Program>();
        try
        {
            return Record.Exception(() => _ = factory.Services);
        }
        finally
        {
            // A host that failed to start can throw again on disposal;
            // that is not what these tests are about.
            try { factory.Dispose(); } catch { /* ignored */ }
            Environment.SetEnvironmentVariable(variable, original);
        }
    }

    /// <summary>
    /// Every spelling of "allow any host" that HostFilteringMiddleware
    /// actually honours. "0.0.0.0" and "[::]" are the ones that matter:
    /// they read like bind addresses, they are trivially mistaken for
    /// configuration rather than a wildcard, and HostFilteringTests
    /// proves the framework really does open up for them.
    /// </summary>
    [Theory]
    [InlineData("*")]
    [InlineData(" * ")]
    [InlineData("0.0.0.0")]
    [InlineData("[::]")]
    [InlineData("glorycafe.com.au;*")]
    [InlineData("glorycafe.com.au; 0.0.0.0")]
    public void Refuses_to_start_on_a_wildcard_host(string allowedHosts)
    {
        var exception = StartupFailureWith("AllowedHosts", allowedHosts);

        Assert.NotNull(exception);
        Assert.Contains("wildcard", exception.ToString());
    }

    /// <summary>
    /// A space is not cosmetic here. The framework never trims, so
    /// " www.glorycafe.com.au" matches no Host header at all and that
    /// hostname returns 400 for every request — a silent outage on a
    /// configuration that reads as correct.
    /// </summary>
    [Theory]
    [InlineData("glorycafe.com.au; www.glorycafe.com.au")]
    [InlineData(" glorycafe.com.au")]
    [InlineData("glorycafe.com.au ")]
    public void Refuses_to_start_on_an_entry_with_surrounding_whitespace(string allowedHosts)
    {
        var exception = StartupFailureWith("AllowedHosts", allowedHosts);

        Assert.NotNull(exception);
        Assert.Contains("whitespace", exception.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(";")]
    public void Refuses_to_start_with_no_host_configured(string allowedHosts)
    {
        var exception = StartupFailureWith("AllowedHosts", allowedHosts);

        Assert.NotNull(exception);
        Assert.Contains("not configured", exception.ToString());
    }

    [Fact]
    public void Starts_with_real_hosts_configured()
    {
        Assert.Null(StartupFailureWith("AllowedHosts", "glorycafe.com.au;www.glorycafe.com.au"));
    }

    [Fact]
    public void Refuses_to_start_with_a_short_signing_key()
    {
        var exception = StartupFailureWith("Jwt__SigningKey", "too-short");

        Assert.NotNull(exception);
        Assert.Contains("Jwt:SigningKey", exception.ToString());
    }
}
