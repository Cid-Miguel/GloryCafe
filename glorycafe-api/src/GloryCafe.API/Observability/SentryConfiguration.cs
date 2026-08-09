using Sentry.Extensibility;

namespace GloryCafe.API.Observability;

public static class SentryConfiguration
{
    /// <summary>
    /// Error tracking, enabled only when a DSN is configured.
    /// <para>
    /// Absent is allowed rather than fatal: a fresh clone and the test
    /// suite should not need an account, and an error tracker being
    /// unreachable is never a reason to refuse to serve coffee. Outside
    /// Development it warns loudly instead, because the alternative to
    /// Sentry is nobody finding out — the owner will not be reading
    /// container logs at 7am.
    /// </para>
    /// </summary>
    public static void ConfigureSentry(this WebApplicationBuilder builder)
    {
        var dsn = builder.Configuration["Sentry:Dsn"];

        if (string.IsNullOrWhiteSpace(dsn))
        {
            if (!builder.Environment.IsDevelopment())
                Serilog.Log.Warning(
                    "Sentry:Dsn is not configured, so unhandled errors will only reach the " +
                    "container log. Nothing will notify anyone that the site is failing.");

            return;
        }

        builder.WebHost.UseSentry(options =>
        {
            options.Dsn = dsn;
            options.Environment = builder.Environment.EnvironmentName;

            // Off, and stated rather than inherited. With this on, Sentry
            // attaches the authenticated user and the client IP to every
            // event; this application's users are cafe customers who never
            // consented to that, and the data would outlive the incident.
            options.SendDefaultPii = false;

            // Request bodies are never captured. An order body carries the
            // customer's name, phone and email in full.
            options.MaxRequestBodySize = RequestSize.None;

            // Only real failures. 4xx are the API telling a client it got
            // the request wrong, which is not an incident.
            options.MinimumEventLevel = LogLevel.Error;
            options.MinimumBreadcrumbLevel = LogLevel.Warning;

            options.SetBeforeSend(ScrubCredentials);
            options.SetBeforeBreadcrumb(ScrubBreadcrumb);
        });
    }

    /// <summary>
    /// Sentry records the full request URL, and two of this application's
    /// URLs carry credentials — the public order token in the path and the
    /// SignalR access token in the query. Serilog never sees the query
    /// string; Sentry does.
    /// </summary>
    /// <remarks>
    /// Public so a test can run a real <see cref="SentryEvent"/> through
    /// it. Nothing has ever reached Sentry from this application — there
    /// is no DSN — so this method's only proof is the test.
    /// </remarks>
    public static SentryEvent? ScrubCredentials(SentryEvent sentryEvent, SentryHint hint)
    {
        var request = sentryEvent.Request;

        if (request is null)
            return sentryEvent;

        if (request.Url is { Length: > 0 } url)
            request.Url = SensitiveUrlRedactor.Url(url);

        if (request.QueryString is { Length: > 0 } query)
            request.QueryString = SensitiveUrlRedactor.QueryString(query);

        ScrubHeaders(request);

        return sentryEvent;
    }

    /// <summary>
    /// Headers are the fourth channel, and the least obvious.
    /// <para>
    /// The confirmation page lives at <c>/order/{token}</c> and calls
    /// <c>/api/orders/{token}</c> from it, so the browser has a referrer
    /// carrying the token. Today it does not arrive: the frontend and the
    /// API are separate origins and
    /// <c>strict-origin-when-cross-origin</c> — ours and the browser
    /// default — strips the path from a cross-origin referrer. That is a
    /// default, not a guarantee. Serving both from one origin, which a
    /// path-based proxy would do, sends the whole path and nothing in this
    /// codebase would object.
    /// </para>
    /// <para>
    /// Authorization and Cookie are removed rather than redacted: unlike a
    /// referrer they have no diagnostic value once emptied, and
    /// <c>SendDefaultPii = false</c> is a setting someone can flip.
    /// </para>
    /// </summary>
    private static void ScrubHeaders(SentryRequest request)
    {
        if (request.Headers.Count == 0)
            return;

        foreach (var name in request.Headers.Keys.ToList())
        {
            if (name.Equals("Referer", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Referrer", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers[name] = SensitiveUrlRedactor.Url(request.Headers[name]);
            }
            else if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase) ||
                     name.Equals("Cookie", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.Remove(name);
            }
        }
    }

    /// <summary>
    /// Breadcrumbs are immutable and the constructor that preserves the
    /// original timestamp is not public, so rebuilding one re-stamps it —
    /// and breadcrumbs are ordered by timestamp, which is most of what
    /// makes them useful. So the original is returned untouched unless
    /// redaction would actually change something, which confines the lost
    /// ordering to the few breadcrumbs that carry a credential.
    /// </summary>
    private static Breadcrumb? ScrubBreadcrumb(Breadcrumb breadcrumb, SentryHint hint)
    {
        if (breadcrumb.Data is null ||
            !breadcrumb.Data.TryGetValue("url", out var url) ||
            string.IsNullOrEmpty(url))
            return breadcrumb;

        var redacted = SensitiveUrlRedactor.Url(url);

        if (redacted == url)
            return breadcrumb;

        var scrubbed = breadcrumb.Data.ToDictionary(
            entry => entry.Key,
            entry => entry.Key == "url" ? redacted : entry.Value);

        // Message and Type are nullable on the breadcrumb but not on the
        // constructor. Anything reaching here came from an HTTP
        // integration, which always sets both; the coalesce is to keep the
        // build clean rather than to handle a case that occurs.
        return new Breadcrumb(
            message: breadcrumb.Message ?? string.Empty,
            type: breadcrumb.Type ?? string.Empty,
            data: scrubbed,
            category: breadcrumb.Category,
            level: breadcrumb.Level);
    }
}
