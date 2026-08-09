using Microsoft.AspNetCore.WebUtilities;

namespace GloryCafe.API.Observability;

/// <summary>
/// Removes credentials from URLs before they are written anywhere that
/// outlives the request.
/// <para>
/// Two of this application's URLs carry secrets, and neither looks like it
/// does:
/// </para>
/// <list type="bullet">
/// <item><c>/api/orders/{token}</c> — the public order token <b>is</b> the
/// authorisation for that endpoint. There is no session and no login; a
/// customer proves the order is theirs by knowing the token. Logging it is
/// logging a credential, and log storage is searchable, shipped and
/// retained for months.</item>
/// <item><c>/hubs/orders?access_token=…</c> — SignalR cannot set an
/// Authorization header on a WebSocket handshake, so the admin's JWT
/// travels in the query string.</item>
/// </list>
/// <para>
/// Redaction is by route shape rather than by recognising the value:
/// a pattern that tries to spot "things that look like tokens" fails
/// silently the day a token's format changes, and fails in the direction
/// that leaks.
/// </para>
/// </summary>
public static class SensitiveUrlRedactor
{
    // URL-safe on purpose: this value goes through query-string
    // encoding, and a bracketed placeholder comes out as
    // "%5Bredacted%5D" — correct, but noise for whoever is reading
    // the log line at the time it matters.
    private const string Placeholder = "REDACTED";

    private static readonly string[] SensitiveQueryKeys =
    [
        "access_token",
    ];

    /// <summary>
    /// Prefixes whose next segment is the public order token.
    /// <para>
    /// Both of them, and the second is the one that is easy to forget.
    /// <c>/api/orders/</c> is this API's own route. <c>/order/</c> is the
    /// <b>frontend's</b> confirmation page, which never touches this
    /// server — but the browser sends it as the <c>Referer</c> of the API
    /// call made from that page, so the token arrives here inside a header
    /// regardless.
    /// </para>
    /// </summary>
    private static readonly string[] TokenBearingPrefixes =
    [
        "/api/orders/",
        "/order/",
    ];

    /// <summary>
    /// Replaces the token segment of a public-order URL. Everything else
    /// is returned unchanged — over-redaction costs the ability to tell
    /// which endpoint was slow.
    /// </summary>
    public static string Path(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;

        foreach (var prefix in TokenBearingPrefixes)
        {
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var remainder = path[prefix.Length..];

            // The prefix with nothing after it carries no token.
            if (remainder.Length == 0)
                return path;

            // A deeper path is a route this redactor was not written for.
            // Redact anyway: guessing that an unknown route is harmless is
            // the assumption that leaks.
            return remainder.Contains('/')
                ? $"{prefix}{Placeholder}/…"
                : $"{prefix}{Placeholder}";
        }

        return path;
    }

    /// <summary>Keeps the keys, drops the values that are credentials.</summary>
    public static string QueryString(string? queryString)
    {
        if (string.IsNullOrEmpty(queryString) || queryString == "?")
            return string.Empty;

        var parsed = QueryHelpers.ParseQuery(queryString);
        var rebuilt = new List<KeyValuePair<string, string?>>();

        foreach (var (key, values) in parsed)
        {
            var sensitive = SensitiveQueryKeys.Contains(key, StringComparer.OrdinalIgnoreCase);

            foreach (var value in values)
                rebuilt.Add(new(key, sensitive ? Placeholder : value));
        }

        return QueryHelpers.AddQueryString(string.Empty, rebuilt);
    }

    /// <summary>
    /// Redacts an absolute or relative URL, query string included.
    /// <para>
    /// The origin is separated first and unconditionally. An earlier
    /// version only did so when a query string was present, which meant
    /// an absolute URL without one was handed whole to
    /// <see cref="Path"/> — a method that only recognises paths — and came
    /// back untouched. That is the shape most Sentry events have.
    /// </para>
    /// </summary>
    public static string Url(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        var queryStart = url.IndexOf('?');
        var withoutQuery = queryStart < 0 ? url : url[..queryStart];
        var query = queryStart < 0 ? string.Empty : url[queryStart..];

        var schemeEnd = withoutQuery.IndexOf("://", StringComparison.Ordinal);

        if (schemeEnd < 0)
            return Path(withoutQuery) + QueryString(query);

        // Absolute URLs keep their origin: it is not a secret, and losing
        // it makes an event harder to place.
        var pathStart = withoutQuery.IndexOf('/', schemeEnd + 3);

        return pathStart < 0
            ? withoutQuery + QueryString(query)
            : withoutQuery[..pathStart] + Path(withoutQuery[pathStart..]) + QueryString(query);
    }
}
