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

    /// <summary>
    /// Runs the guard the way a deployment hits it. Every other test here
    /// runs as "Testing", where local storage is deliberately permitted —
    /// so the production behaviour needs the environment moved out from
    /// under it. The fixture's other variables already satisfy the rest of
    /// the guards, so only the one under test can trip.
    /// </summary>
    private static Exception? ProductionStartupFailureWith(params (string Key, string? Value)[] overrides)
    {
        var applied = new List<(string Key, string? Original)>
        {
            ("ASPNETCORE_ENVIRONMENT", Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")),
        };
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Production");

        foreach (var (key, value) in overrides)
        {
            applied.Add((key, Environment.GetEnvironmentVariable(key)));
            Environment.SetEnvironmentVariable(key, value);
        }

        var factory = new WebApplicationFactory<Program>();
        try
        {
            return Record.Exception(() => _ = factory.Services);
        }
        finally
        {
            try { factory.Dispose(); } catch { /* ignored */ }
            foreach (var (key, original) in applied)
                Environment.SetEnvironmentVariable(key, original);
        }
    }

    /// <summary>
    /// Local storage in a deployment does not fail. It works perfectly
    /// until the next redeploy, and then every photo the owner uploaded is
    /// gone while the database still references all of them.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("local")]
    public void Refuses_to_start_on_local_storage_outside_development(string? provider)
    {
        var exception = ProductionStartupFailureWith(("Storage__Provider", provider));

        Assert.NotNull(exception);
        Assert.Contains("does not survive a redeploy", exception.ToString());
    }

    /// <summary>
    /// Named one by one, because this is read at deploy time by someone
    /// who needs to know which secret they missed — not that "R2 is
    /// misconfigured".
    /// </summary>
    [Fact]
    public void Naming_object_storage_without_its_secrets_names_every_missing_one()
    {
        var exception = ProductionStartupFailureWith(
            ("Storage__Provider", "r2"),
            ("Storage__R2__BucketName", null),
            ("Storage__R2__ServiceUrl", null),
            ("Storage__R2__AccessKeyId", null),
            ("Storage__R2__SecretAccessKey", null));

        Assert.NotNull(exception);

        var message = exception.ToString();
        Assert.Contains("Storage__R2__BucketName", message);
        Assert.Contains("Storage__R2__ServiceUrl", message);
        Assert.Contains("Storage__R2__AccessKeyId", message);
        Assert.Contains("Storage__R2__SecretAccessKey", message);
    }

    [Fact]
    public void Object_storage_with_its_secrets_starts_in_production()
    {
        Assert.Null(ProductionStartupFailureWith(
            ("Storage__Provider", "r2"),
            ("Storage__R2__BucketName", "glorycafe-images"),
            ("Storage__R2__ServiceUrl", "https://example.r2.cloudflarestorage.com"),
            ("Storage__R2__AccessKeyId", "placeholder-key-id"),
            ("Storage__R2__SecretAccessKey", "placeholder-secret")));
    }

    [Fact]
    public void Refuses_to_start_with_a_short_signing_key()
    {
        var exception = StartupFailureWith("Jwt__SigningKey", "too-short");

        Assert.NotNull(exception);
        Assert.Contains("Jwt:SigningKey", exception.ToString());
    }

    /// <summary>
    /// The trap this guard exists for: an environment variable overrides
    /// ONE ELEMENT of a configuration array, it does not replace the
    /// array. appsettings.json ships two localhost origins for the dev
    /// server, so an operator who sets Cors__AllowedOrigins__0 to the real
    /// site leaves index 1 untouched — and the API keeps accepting
    /// credentialed requests from https://localhost:5173.
    ///
    /// The fixture sets both indices, so overriding one back to a
    /// development origin is exactly the mistake being reproduced.
    /// </summary>
    [Theory]
    [InlineData("Cors__AllowedOrigins__0")]
    [InlineData("Cors__AllowedOrigins__1")]
    public void Refuses_to_start_when_a_development_origin_survives(string variable)
    {
        var exception = StartupFailureWith(variable, "https://localhost:5173");

        Assert.NotNull(exception);
        Assert.Contains("Cors:AllowedOrigins", exception.ToString());
        // The message has to name the index, or the operator is left
        // hunting through an array for the one they missed.
        Assert.Contains(variable[^1], exception.ToString());
    }

    /// <summary>
    /// 127.0.0.1 is the same mistake wearing different clothes, and a
    /// guard that only matched the literal string "localhost" would let
    /// it through.
    /// </summary>
    [Fact]
    public void Catches_a_loopback_origin_that_does_not_say_localhost()
    {
        var exception = StartupFailureWith("Cors__AllowedOrigins__0", "http://127.0.0.1:5173");

        Assert.NotNull(exception);
        Assert.Contains("development default", exception.ToString());
    }

    /// <summary>
    /// And the guard must not fire on a real origin, or nothing deploys.
    /// </summary>
    [Fact]
    public void Starts_when_every_origin_is_a_real_one()
    {
        Assert.Null(StartupFailureWith("Cors__AllowedOrigins__0", "https://glorycafe.pages.dev"));
    }
}
