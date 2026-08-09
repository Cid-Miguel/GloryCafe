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

    /// <summary>
    /// appsettings.json ships a localhost default so a fresh clone runs.
    /// Reaching a deployment with it would mean every product image points
    /// at a machine no customer can reach — a healthy-looking app serving
    /// nothing but broken photos, with no error to explain it.
    /// </summary>
    [Theory]
    [InlineData("http://localhost:5089/uploads")]
    [InlineData("http://127.0.0.1:5089/uploads")]
    [InlineData("https://[::1]/uploads")]
    public void Refuses_to_start_on_a_loopback_image_origin(string publicBaseUrl)
    {
        var exception = StartupFailureWith("Storage__PublicBaseUrl", publicBaseUrl);

        Assert.NotNull(exception);
        Assert.Contains("loopback", exception.ToString());
    }

    /// <summary>
    /// The defect this whole indirection exists to prevent: a relative
    /// value resolves against the frontend's origin, not the API's.
    /// </summary>
    [Theory]
    [InlineData("/uploads")]
    [InlineData("uploads")]
    [InlineData("")]
    public void Refuses_to_start_on_an_image_origin_that_is_not_an_absolute_url(string publicBaseUrl)
    {
        var exception = StartupFailureWith("Storage__PublicBaseUrl", publicBaseUrl);

        Assert.NotNull(exception);
        Assert.Contains("Storage:PublicBaseUrl", exception.ToString());
    }

    [Fact]
    public void Starts_with_a_real_image_origin()
    {
        Assert.Null(StartupFailureWith("Storage__PublicBaseUrl", "https://pub-abc123.r2.dev"));
    }

    [Fact]
    public void Refuses_to_start_on_an_unknown_storage_provider()
    {
        var exception = StartupFailureWith("Storage__Provider", "s3");

        Assert.NotNull(exception);
        Assert.Contains("Storage:Provider", exception.ToString());
    }

    [Fact]
    public void Refuses_to_start_with_a_short_signing_key()
    {
        var exception = StartupFailureWith("Jwt__SigningKey", "too-short");

        Assert.NotNull(exception);
        Assert.Contains("Jwt:SigningKey", exception.ToString());
    }
}
