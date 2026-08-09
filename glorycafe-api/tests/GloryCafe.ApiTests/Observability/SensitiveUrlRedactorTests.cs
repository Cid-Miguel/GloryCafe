using GloryCafe.API.Observability;

namespace GloryCafe.ApiTests.Observability;

/// <summary>
/// Two of this application's URLs are credentials, and both of them look
/// ordinary. These assert that neither reaches a log line or a Sentry
/// event — and, just as importantly, that everything else survives
/// intact, because a redactor that eats the path destroys the ability to
/// tell which endpoint failed. (GC-007 · S8)
/// </summary>
public class SensitiveUrlRedactorTests
{
    private const string Token = "Zx9kQm2pLr7TvA1sB4nHcw";

    // ── The public order token ────────────────────────────────────────

    [Fact]
    public void The_public_order_token_never_survives_a_path()
    {
        var redacted = SensitiveUrlRedactor.Path($"/api/orders/{Token}");

        Assert.DoesNotContain(Token, redacted);
        Assert.Equal("/api/orders/REDACTED", redacted);
    }

    /// <summary>The endpoint must still be identifiable — that is the point of logging it.</summary>
    [Fact]
    public void Redacting_the_token_leaves_the_route_readable()
    {
        Assert.StartsWith("/api/orders/", SensitiveUrlRedactor.Path($"/api/orders/{Token}"));
    }

    [Theory]
    [InlineData("/api/orders")]
    [InlineData("/api/orders/")]
    [InlineData("/api/products")]
    [InlineData("/api/admin/orders/42")]
    [InlineData("/health")]
    [InlineData("/uploads/products/abc.jpg")]
    public void Paths_without_a_token_are_left_alone(string path)
    {
        Assert.Equal(path, SensitiveUrlRedactor.Path(path));
    }

    /// <summary>
    /// Route matching is case-insensitive in ASP.NET, so a request to
    /// /API/Orders/{token} reaches the same endpoint and carries the same
    /// credential.
    /// </summary>
    [Fact]
    public void Casing_does_not_smuggle_the_token_past()
    {
        Assert.DoesNotContain(Token, SensitiveUrlRedactor.Path($"/API/Orders/{Token}"));
    }

    /// <summary>A route this redactor was not written for must not leak its first segment.</summary>
    [Fact]
    public void A_deeper_order_route_is_still_redacted()
    {
        var redacted = SensitiveUrlRedactor.Path($"/api/orders/{Token}/items");

        Assert.DoesNotContain(Token, redacted);
    }

    // ── The SignalR access token ──────────────────────────────────────

    [Fact]
    public void The_signalr_access_token_never_survives_a_query_string()
    {
        var redacted = SensitiveUrlRedactor.QueryString(
            "?access_token=eyJhbGciOiJIUzI1NiJ9.payload.signature");

        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiJ9", redacted);
        Assert.Contains("access_token=", redacted);
        Assert.Contains("REDACTED", redacted);
    }

    [Fact]
    public void Harmless_query_values_are_kept()
    {
        var redacted = SensitiveUrlRedactor.QueryString("?categoryId=3&access_token=secret-value");

        Assert.Contains("categoryId=3", redacted);
        Assert.DoesNotContain("secret-value", redacted);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?")]
    public void An_absent_query_string_stays_absent(string queryString)
    {
        Assert.Equal(string.Empty, SensitiveUrlRedactor.QueryString(queryString));
    }

    // ── Whole URLs, which is what Sentry records ──────────────────────

    [Fact]
    public void An_absolute_url_loses_both_credentials_and_keeps_its_origin()
    {
        var redacted = SensitiveUrlRedactor.Url(
            $"https://glorycafe.com.au/api/orders/{Token}?access_token=secret-value");

        Assert.DoesNotContain(Token, redacted);
        Assert.DoesNotContain("secret-value", redacted);

        // The origin is not a secret, and without it an event is harder to place.
        Assert.StartsWith("https://glorycafe.com.au/api/orders/", redacted);
    }

    /// <summary>
    /// The blind spot in the first version of these tests: every absolute
    /// case carried a query string, and the redactor only separated the
    /// origin when one was present. A URL with no query — the shape most
    /// Sentry events have — came back untouched.
    /// </summary>
    [Fact]
    public void An_absolute_url_with_no_query_string_still_loses_the_token()
    {
        var redacted = SensitiveUrlRedactor.Url($"https://api.glorycafe.com.au/api/orders/{Token}");

        Assert.DoesNotContain(Token, redacted);
        Assert.Equal("https://api.glorycafe.com.au/api/orders/REDACTED", redacted);
    }

    /// <summary>
    /// The frontend's own confirmation route. It never reaches this
    /// server, but the browser sends it as the Referer of the API call
    /// made from that page.
    /// </summary>
    [Theory]
    [InlineData("/order/")]
    [InlineData("https://glorycafe.com.au/order/")]
    public void The_frontend_confirmation_route_is_redacted_too(string prefix)
    {
        var redacted = SensitiveUrlRedactor.Url($"{prefix}{Token}");

        Assert.DoesNotContain(Token, redacted);
        Assert.Contains("/order/REDACTED", redacted);
    }

    [Fact]
    public void An_ordinary_url_is_unchanged_apart_from_its_query_encoding()
    {
        var redacted = SensitiveUrlRedactor.Url("https://glorycafe.com.au/api/products");

        Assert.Equal("https://glorycafe.com.au/api/products", redacted);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_in_means_nothing_out(string? url)
    {
        Assert.Equal(string.Empty, SensitiveUrlRedactor.Url(url));
    }
}
