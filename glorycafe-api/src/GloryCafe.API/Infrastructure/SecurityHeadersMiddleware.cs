namespace GloryCafe.API.Infrastructure;

/// <summary>
/// Applies the response hardening headers.
/// <para>
/// The headers are attached through <see cref="HttpResponse.OnStarting(Func{Task})"/>
/// rather than being written on the way in, and that detail is the whole
/// point of this class. <c>ExceptionHandlerMiddleware</c> calls
/// <c>Response.Clear()</c> before it writes ProblemDetails, which discards
/// every header already set on the response — so setting them eagerly
/// meant a 500 was the one response that reached the browser with no
/// protection, no matter which side of the exception handler this
/// middleware sat on. Reordering does not fix it; deferring does, because
/// <c>OnStarting</c> callbacks survive <c>Clear()</c> and run immediately
/// before the headers are flushed. (GC-007 · S11)
/// </para>
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string? _publicAssetPrefix;

    /// <param name="publicAssetPrefix">
    /// Empty means this app serves no public assets. Empty rather than
    /// null because UseMiddleware resolves constructor arguments by their
    /// runtime type, and a null argument matches nothing — passing one
    /// fails at startup with "a suitable constructor could not be located".
    /// </param>
    public SecurityHeadersMiddleware(RequestDelegate next, string publicAssetPrefix)
    {
        _next = next;
        _publicAssetPrefix = string.IsNullOrEmpty(publicAssetPrefix) ? null : publicAssetPrefix;
    }

    public Task Invoke(HttpContext context)
    {
        // Product images are public assets fetched by the frontend from a
        // different origin, so same-origin would block every one of them —
        // the CORP half of S7. Everything else this app serves is JSON for
        // its own frontend and stays locked to same-origin.
        //
        // Evaluated here rather than inside the callback because the path
        // is known now, and the callback runs after routing has finished
        // with the request.
        var isPublicAsset =
            _publicAssetPrefix is not null &&
            context.Request.Path.StartsWithSegments(_publicAssetPrefix);

        context.Response.OnStarting(state =>
        {
            var headers = ((HttpResponse)state).Headers;

            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-Frame-Options"] = "DENY";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Cross-Origin-Resource-Policy"] = isPublicAsset ? "cross-origin" : "same-origin";

            // This host serves JSON and images, never markup. Locking the
            // document down to nothing means a response body that ever
            // gets rendered as HTML — an error page, a reflected value —
            // cannot load or execute anything. frame-ancestors is the
            // modern half of X-Frame-Options above.
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";

            headers.Remove("Server");
            headers.Remove("X-Powered-By");

            return Task.CompletedTask;
        }, context.Response);

        return _next(context);
    }
}

public static class SecurityHeadersMiddlewareExtensions
{
    /// <param name="publicAssetPrefix">
    /// Request path prefix served as public, cross-origin-readable assets.
    /// Null means everything is same-origin.
    /// </param>
    public static IApplicationBuilder UseSecurityHeaders(
        this IApplicationBuilder app,
        string? publicAssetPrefix = null)
        => app.UseMiddleware<SecurityHeadersMiddleware>(publicAssetPrefix ?? string.Empty);
}
