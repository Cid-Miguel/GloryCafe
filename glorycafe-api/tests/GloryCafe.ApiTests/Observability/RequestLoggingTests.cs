using System.Net;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.API.Observability;
using Microsoft.AspNetCore.Http;
using Serilog;
using Serilog.Events;

namespace GloryCafe.ApiTests.Observability;

/// <summary>
/// What the request log actually records. The redactor being correct is
/// worth nothing if the enricher writes it somewhere the message template
/// never reads — the log would carry the raw token and every redactor
/// test would still pass.
/// </summary>
public class RequestLoggingTests
{
    /// <summary>Records what the enricher writes, which is what the log line is built from.</summary>
    private sealed class RecordingDiagnosticContext : IDiagnosticContext
    {
        public Dictionary<string, object?> Properties { get; } = new();

        public void Set(string propertyName, object? value, bool destructureObjects = false)
            => Properties[propertyName] = value;

        public void SetException(Exception exception) { }
    }

    private static RecordingDiagnosticContext Enrich(string path, string queryString = "")
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;
        httpContext.Request.QueryString = new QueryString(queryString);
        httpContext.TraceIdentifier = "trace-abc-123";

        var recorded = new RecordingDiagnosticContext();
        ObservabilitySetup.EnrichWithRedactedRequest(recorded, httpContext);

        return recorded;
    }

    [Fact]
    public void The_logged_path_is_the_redacted_one()
    {
        const string token = "Zx9kQm2pLr7TvA1sB4nHcw";

        var recorded = Enrich($"/api/orders/{token}");

        Assert.Equal("/api/orders/REDACTED", recorded.Properties["Path"]);
        Assert.DoesNotContain(token, string.Join(" ", recorded.Properties.Values));
    }

    [Fact]
    public void The_logged_query_string_is_the_redacted_one()
    {
        var recorded = Enrich("/hubs/orders", "?access_token=header.payload.signature");

        Assert.DoesNotContain("header.payload.signature", string.Join(" ", recorded.Properties.Values));
        Assert.Contains("REDACTED", recorded.Properties["QueryString"]!.ToString());
    }

    /// <summary>
    /// The property the enricher writes must be the one the message
    /// template reads. Serilog sets its own RequestPath from the raw
    /// request, so naming that would put the two writers in a race whose
    /// losing outcome is the token in the log.
    /// </summary>
    [Fact]
    public void The_property_the_template_reads_is_the_one_that_is_set()
    {
        var recorded = Enrich("/api/products");

        Assert.Contains("Path", recorded.Properties.Keys);
        Assert.DoesNotContain("RequestPath", recorded.Properties.Keys);
    }

    [Fact]
    public void An_ordinary_request_logs_no_query_property()
    {
        Assert.DoesNotContain("QueryString", Enrich("/api/products").Properties.Keys);
    }

    [Fact]
    public void The_trace_id_travels_with_the_log_line()
    {
        Assert.Equal("trace-abc-123", Enrich("/api/products").Properties["TraceId"]);
    }
}

/// <summary>
/// The trace id on the wire. It is the one string that ties a customer
/// saying "it broke" to a line in the log, so it has to survive the
/// responses where things actually broke.
/// </summary>
public class TraceIdHeaderTests : ApiTestBase
{
    public TraceIdHeaderTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Successful_responses_carry_a_trace_id()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/products");

        await AssertStatusAsync(HttpStatusCode.OK, response);
        Assert.NotEmpty(Assert.Single(response.Headers.GetValues(TraceIdMiddleware.HeaderName)));
    }

    /// <summary>
    /// The exception handler clears the response before writing
    /// ProblemDetails. A header set on the way in would be gone from
    /// exactly the response worth correlating.
    /// </summary>
    [Fact]
    public async Task Failed_responses_carry_a_trace_id()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/orders/definitely-not-a-real-token");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEmpty(Assert.Single(response.Headers.GetValues(TraceIdMiddleware.HeaderName)));
    }

    /// <summary>
    /// The token must not come back in the error either. An exception
    /// message travels further than a response body: into the log line,
    /// into the Sentry event and into its stack trace, none of which a
    /// URL redactor can reach.
    /// </summary>
    [Fact]
    public async Task A_rejected_token_is_not_echoed_back()
    {
        const string token = "Zx9kQm2pLr7TvA1sB4nHcw";
        using var client = CreateClient();

        var response = await client.GetAsync($"/api/orders/{token}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.DoesNotContain(token, body);
    }

    [Fact]
    public async Task The_header_matches_the_trace_id_in_the_problem_details()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/orders/definitely-not-a-real-token");

        var header = Assert.Single(response.Headers.GetValues(TraceIdMiddleware.HeaderName));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Contains(header, body);
    }
}
