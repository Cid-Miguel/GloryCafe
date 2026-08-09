using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace GloryCafe.API.Observability;

public static class ObservabilitySetup
{
    /// <summary>
    /// Structured logs to stdout, which is the only log sink a container
    /// platform reads.
    /// <para>
    /// JSON outside Development, because the aggregator can only filter on
    /// fields it can parse — "find every 500 on /api/orders last Tuesday"
    /// is a query against JSON and a regex against text. In Development it
    /// stays human-readable: nobody greps their own console.
    /// </para>
    /// </summary>
    public static void ConfigureSerilog(this IHostApplicationBuilder builder)
    {
        var isDevelopment = builder.Environment.IsDevelopment();

        var configuration = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            // Last line of defence, and the only one that sees every
            // event: middleware-level redaction cannot reach the
            // RequestPath that Serilog and ASP.NET attach themselves.
            .Enrich.With(new RedactRequestPathEnricher())
            .Enrich.WithProperty("Application", "glorycafe-api")
            .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName);

        if (isDevelopment)
        {
            configuration.WriteTo.Console(
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}");
        }
        else
        {
            configuration.WriteTo.Console(new CompactJsonFormatter());
        }

        Log.Logger = configuration.CreateLogger();

        builder.Logging.ClearProviders();

        // Services.AddSerilog, not Logging.AddSerilog: the first also
        // registers DiagnosticContext, which UseSerilogRequestLogging
        // constructor-injects. With only the logging provider the
        // application starts perfectly and then fails every request,
        // because the middleware is not built until one arrives.
        builder.Services.AddSerilog(Log.Logger, dispose: true);
    }

    /// <summary>
    /// One summary line per request instead of the framework's three, with
    /// the URL run through <see cref="SensitiveUrlRedactor"/> first.
    /// <para>
    /// The template names <c>Path</c> rather than Serilog's own
    /// <c>RequestPath</c> because the middleware writes that one last and
    /// would overwrite anything set here. That is a rendering choice only:
    /// it decides what the message reads, not what the event contains.
    /// <b>The raw RequestPath is still attached to the event</b>, and
    /// <see cref="RedactRequestPathEnricher"/> is what removes it.
    /// </para>
    /// </summary>
    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app)
        => app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate =
                "HTTP {RequestMethod} {Path} responded {StatusCode} in {Elapsed:0.0000} ms";

            options.GetLevel = (httpContext, elapsed, exception) =>
            {
                if (exception is not null || httpContext.Response.StatusCode >= 500)
                    return LogEventLevel.Error;

                // The platform polls /health every 15 seconds. At
                // Information that is 5,760 log lines a day saying nothing
                // happened, which is how a real signal gets buried.
                if (httpContext.Request.Path.StartsWithSegments("/health"))
                    return LogEventLevel.Verbose;

                return httpContext.Response.StatusCode >= 400
                    ? LogEventLevel.Warning
                    : LogEventLevel.Information;
            };

            options.EnrichDiagnosticContext = EnrichWithRedactedRequest;
        });

    /// <summary>
    /// Named rather than inlined so it can be tested directly. The wiring
    /// is the part most likely to be wrong — the redaction itself is
    /// covered, but writing it to a property the message template does not
    /// name would leave the raw token in the log with every test still
    /// green.
    /// </summary>
    public static void EnrichWithRedactedRequest(
        IDiagnosticContext diagnosticContext,
        HttpContext httpContext)
    {
        diagnosticContext.Set("Path", SensitiveUrlRedactor.Path(httpContext.Request.Path));
        diagnosticContext.Set("TraceId", httpContext.TraceIdentifier);

        var query = SensitiveUrlRedactor.QueryString(httpContext.Request.QueryString.Value);

        if (query.Length > 0)
            diagnosticContext.Set("QueryString", query);
    }
}
