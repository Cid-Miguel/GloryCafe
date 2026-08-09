using GloryCafe.API.Observability;

namespace GloryCafe.ApiTests.Observability;

/// <summary>
/// Sentry events, scrubbed. This application has no DSN, so nothing has
/// ever been sent and these tests are the only evidence the scrubber
/// works at all.
///
/// The header case is the one that matters. The confirmation page lives at
/// <c>/order/{token}</c> and calls the API from it, so the browser has a
/// referrer carrying the token. Today it does not arrive — the two are
/// separate origins and strict-origin-when-cross-origin strips the path —
/// but that is a browser default protecting a credential, which is not a
/// control this codebase owns. (GC-007 · S8)
/// </summary>
public class SentryScrubbingTests
{
    private const string Token = "Zx9kQm2pLr7TvA1sB4nHcw";

    private static SentryEvent Scrub(SentryRequest request)
    {
        var sentryEvent = new SentryEvent { Request = request };
        return SentryConfiguration.ScrubCredentials(sentryEvent, new SentryHint())!;
    }

    private static string Everything(SentryEvent sentryEvent)
    {
        var request = sentryEvent.Request;
        return string.Join(
            " | ",
            request.Url,
            request.QueryString,
            string.Join(" ", request.Headers.Select(h => $"{h.Key}={h.Value}")));
    }

    [Fact]
    public void The_token_does_not_survive_a_referer_from_the_confirmation_page()
    {
        var scrubbed = Scrub(new SentryRequest
        {
            Url = "https://api.glorycafe.com.au/api/products",
            Headers = { ["Referer"] = $"https://glorycafe.com.au/order/{Token}" },
        });

        Assert.DoesNotContain(Token, Everything(scrubbed));
        Assert.Contains("glorycafe.com.au/order/", scrubbed.Request.Headers["Referer"]);
    }

    /// <summary>Header names are case-insensitive on the wire and must be here too.</summary>
    [Theory]
    [InlineData("Referer")]
    [InlineData("referer")]
    [InlineData("REFERER")]
    [InlineData("Referrer")]
    public void Any_spelling_of_the_referrer_header_is_redacted(string headerName)
    {
        var scrubbed = Scrub(new SentryRequest
        {
            Headers = { [headerName] = $"https://glorycafe.com.au/order/{Token}" },
        });

        Assert.DoesNotContain(Token, Everything(scrubbed));
    }

    [Fact]
    public void The_token_does_not_survive_the_url()
    {
        var scrubbed = Scrub(new SentryRequest
        {
            Url = $"https://api.glorycafe.com.au/api/orders/{Token}",
        });

        Assert.DoesNotContain(Token, Everything(scrubbed));
    }

    [Fact]
    public void The_signalr_token_does_not_survive_the_query_string()
    {
        var scrubbed = Scrub(new SentryRequest
        {
            Url = "https://api.glorycafe.com.au/hubs/orders",
            QueryString = "?access_token=header.payload.signature",
        });

        Assert.DoesNotContain("header.payload.signature", Everything(scrubbed));
    }

    /// <summary>
    /// Removed, not blanked. Emptied they carry no diagnostic value, and
    /// SendDefaultPii is a setting someone can flip.
    /// </summary>
    [Fact]
    public void Credential_headers_are_removed_entirely()
    {
        var scrubbed = Scrub(new SentryRequest
        {
            Headers =
            {
                ["Authorization"] = "Bearer header.payload.signature",
                ["Cookie"] = "session=abc123",
                ["User-Agent"] = "Mozilla/5.0",
            },
        });

        Assert.False(scrubbed.Request.Headers.ContainsKey("Authorization"));
        Assert.False(scrubbed.Request.Headers.ContainsKey("Cookie"));
        Assert.DoesNotContain("header.payload.signature", Everything(scrubbed));
        Assert.DoesNotContain("abc123", Everything(scrubbed));
    }

    /// <summary>
    /// Over-redaction has a cost: an event with no user agent and no
    /// referrer is an event nobody can reproduce.
    /// </summary>
    [Fact]
    public void Headers_that_are_not_credentials_are_kept()
    {
        var scrubbed = Scrub(new SentryRequest
        {
            Headers =
            {
                ["User-Agent"] = "Mozilla/5.0",
                ["Accept-Language"] = "en-AU",
                ["Referer"] = "https://glorycafe.com.au/menu",
            },
        });

        Assert.Equal("Mozilla/5.0", scrubbed.Request.Headers["User-Agent"]);
        Assert.Equal("en-AU", scrubbed.Request.Headers["Accept-Language"]);
        Assert.Equal("https://glorycafe.com.au/menu", scrubbed.Request.Headers["Referer"]);
    }

    [Fact]
    public void An_event_without_a_request_passes_through()
    {
        var sentryEvent = new SentryEvent();

        Assert.NotNull(SentryConfiguration.ScrubCredentials(sentryEvent, new SentryHint()));
    }
}
