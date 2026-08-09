using GloryCafe.API.Observability;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;

namespace GloryCafe.ApiTests.Observability;

/// <summary>
/// The enricher is the load-bearing piece of the redaction, and it earned
/// that role by the middleware approach failing.
///
/// Redacting inside the request-logging middleware left the token in the
/// log anyway: Serilog and ASP.NET both attach their own
/// <c>RequestPath</c>, built from the raw request, to every event raised
/// during it. The clean copy sat next to the leaking one. Only enrichment
/// runs over every event whoever raised it. (GC-007 · S8)
/// </summary>
public class RedactRequestPathEnricherTests
{
    private const string Token = "Zx9kQm2pLr7TvA1sB4nHcw";

    private static LogEvent EventWith(params (string Name, object Value)[] properties)
    {
        var logEvent = new LogEvent(
            DateTimeOffset.UnixEpoch,
            LogEventLevel.Information,
            exception: null,
            new MessageTemplate("test", []),
            []);

        foreach (var (name, value) in properties)
            logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(value)));

        return logEvent;
    }

    private static LogEvent Enrich(LogEvent logEvent)
    {
        new RedactRequestPathEnricher().Enrich(logEvent, new PropertyFactory());
        return logEvent;
    }

    private static string? Read(LogEvent logEvent, string property) =>
        logEvent.Properties.TryGetValue(property, out var value) && value is ScalarValue scalar
            ? scalar.Value?.ToString()
            : null;

    private sealed class PropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false)
            => new(name, new ScalarValue(value));
    }

    [Fact]
    public void The_token_is_removed_from_the_property_serilog_attaches_itself()
    {
        var enriched = Enrich(EventWith(("RequestPath", $"/api/orders/{Token}")));

        Assert.Equal("/api/orders/REDACTED", Read(enriched, "RequestPath"));
    }

    [Fact]
    public void Ordinary_paths_are_left_exactly_as_they_were()
    {
        var enriched = Enrich(EventWith(("RequestPath", "/api/admin/orders/42")));

        Assert.Equal("/api/admin/orders/42", Read(enriched, "RequestPath"));
    }

    /// <summary>
    /// Events raised by the application itself — the handled-exception
    /// line, for one — carry RequestPath from the logging scope rather
    /// than from the request-logging middleware. Those were the ones the
    /// middleware-level fix never touched.
    /// </summary>
    [Fact]
    public void An_event_this_application_raised_is_redacted_too()
    {
        var enriched = Enrich(EventWith(
            ("RequestPath", $"/api/orders/{Token}"),
            ("SourceContext", "GloryCafe.API.Infrastructure.GlobalExceptionHandler")));

        Assert.DoesNotContain(Token, Read(enriched, "RequestPath"));
        Assert.Equal(
            "GloryCafe.API.Infrastructure.GlobalExceptionHandler",
            Read(enriched, "SourceContext"));
    }

    [Fact]
    public void An_event_with_no_request_path_is_untouched()
    {
        var enriched = Enrich(EventWith(("Application", "glorycafe-api")));

        Assert.False(enriched.Properties.ContainsKey("RequestPath"));
        Assert.Equal("glorycafe-api", Read(enriched, "Application"));
    }

    [Fact]
    public void A_non_string_request_path_does_not_throw()
    {
        var enriched = Enrich(EventWith(("RequestPath", 42)));

        Assert.Equal("42", Read(enriched, "RequestPath"));
    }
}
