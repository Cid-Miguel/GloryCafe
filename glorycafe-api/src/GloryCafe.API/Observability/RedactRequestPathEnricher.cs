using Serilog.Core;
using Serilog.Events;

namespace GloryCafe.API.Observability;

/// <summary>
/// Redacts <c>RequestPath</c> on every log event.
/// <para>
/// This exists because redacting at the middleware was not enough, and
/// the way it failed is worth recording. The request-logging middleware
/// writes its own <c>RequestPath</c> from the raw request, and so does
/// ASP.NET's logging scope, so every event raised during a request
/// carries the unredacted path — including the ones this application
/// writes itself, like the handled-exception line. Setting a differently
/// named property alongside it did not remove anything; it just put a
/// clean copy next to the leaking one.
/// </para>
/// <para>
/// Enriching is the only layer that sees every event regardless of who
/// raised it, which is the property this needs. (GC-007 · S8)
/// </para>
/// </summary>
public class RedactRequestPathEnricher : ILogEventEnricher
{
    private const string PropertyName = "RequestPath";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (!logEvent.Properties.TryGetValue(PropertyName, out var property))
            return;

        if (property is not ScalarValue { Value: string path })
            return;

        var redacted = SensitiveUrlRedactor.Path(path);

        // Most requests carry no credential, and rewriting an unchanged
        // value would allocate on every log line for nothing.
        if (redacted == path)
            return;

        logEvent.AddOrUpdateProperty(
            new LogEventProperty(PropertyName, new ScalarValue(redacted)));
    }
}
