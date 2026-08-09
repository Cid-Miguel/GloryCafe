namespace GloryCafe.API.Observability;

/// <summary>
/// Puts the request's trace id on every response.
/// <para>
/// The id already exists — ASP.NET assigns one per request and
/// GlobalExceptionHandler already returns it inside ProblemDetails — but
/// only on failures, which is exactly when a customer cannot read it.
/// Emitting it always gives the frontend something to show on an error
/// screen and gives support one string that ties a complaint to a log
/// line.
/// </para>
/// <para>
/// Set through <c>OnStarting</c> for the same reason the security headers
/// are: the exception handler clears the response before writing its own,
/// which would drop a header set on the way in. That is the response this
/// header matters on most.
/// </para>
/// </summary>
public class TraceIdMiddleware
{
    public const string HeaderName = "X-Trace-Id";

    private readonly RequestDelegate _next;

    public TraceIdMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task Invoke(HttpContext context)
    {
        context.Response.OnStarting(state =>
        {
            var httpContext = (HttpContext)state;
            httpContext.Response.Headers[HeaderName] = httpContext.TraceIdentifier;
            return Task.CompletedTask;
        }, context);

        return _next(context);
    }
}

public static class TraceIdMiddlewareExtensions
{
    public static IApplicationBuilder UseTraceId(this IApplicationBuilder app)
        => app.UseMiddleware<TraceIdMiddleware>();
}
