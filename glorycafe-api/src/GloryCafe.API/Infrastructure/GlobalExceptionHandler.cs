using GloryCafe.API.Observability;
using GloryCafe.Application.Common.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace GloryCafe.API.Infrastructure;

public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger,
        IHostEnvironment env)
    {
        _logger = logger;
        _env = env;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (status, title, problem) = Map(exception);

        if (status >= 500)
            _logger.LogError(exception, "Unhandled exception: {Message}", exception.Message);
        else
            _logger.LogInformation(exception, "Handled exception: {Message}", exception.Message);

        problem.Status = status;
        problem.Title = title;
        problem.Type = $"https://httpstatuses.io/{status}";
        // Redacted like everything else. The customer sent the token so
        // returning it discloses nothing to them — but this body is what a
        // frontend error handler forwards on, and the point of the
        // redaction is that the token exists in the customer's URL bar and
        // nowhere else durable.
        problem.Instance = SensitiveUrlRedactor.Path(httpContext.Request.Path);
        problem.Extensions["traceId"] = httpContext.TraceIdentifier;

        httpContext.Response.StatusCode = status;
        httpContext.Response.ContentType = "application/problem+json";

        // RFC 9110 §15.5.2: a 401 MUST carry WWW-Authenticate. The JWT
        // handler adds it when it issues a challenge, but a rejected login
        // arrives here as an exception and never touches that path, so
        // this is the only 401 in the app that would otherwise ship
        // without it. (GC-007 · S10)
        if (status == StatusCodes.Status401Unauthorized)
            httpContext.Response.Headers.WWWAuthenticate = "Bearer";
        await httpContext.Response.WriteAsJsonAsync(problem, problem.GetType(), options: null, cancellationToken: cancellationToken);
        return true;
    }

    private (int status, string title, ProblemDetails problem) Map(Exception ex)
    {
        switch (ex)
        {
            case ValidationException vex:
                var validation = new ValidationProblemDetails(vex.Errors)
                {
                    Detail = "One or more validation errors occurred."
                };
                return (StatusCodes.Status400BadRequest, "Validation failed", validation);

            case NotFoundException:
                return (StatusCodes.Status404NotFound, "Resource not found", new ProblemDetails
                {
                    Detail = ex.Message
                });

            case InvalidCredentialsException:
                return (StatusCodes.Status401Unauthorized, "Invalid credentials", new ProblemDetails
                {
                    Detail = ex.Message
                });

            // 423, not 429. The rate limiter already owns 429, and the two
            // mean different things to whoever is reading the screen: 429
            // clears in a minute, this one does not. A client that
            // collapsed them would tell a locked-out owner to wait a
            // minute, fifteen times. (GC-007 · S4)
            case AccountLockedException:
                return (StatusCodes.Status423Locked, "Account locked", new ProblemDetails
                {
                    Detail = ex.Message
                });

            case ConcurrencyException:
                return (StatusCodes.Status409Conflict, "Changed by someone else", new ProblemDetails
                {
                    Detail = ex.Message
                });

            case ConflictException:
                return (StatusCodes.Status409Conflict, "Conflict", new ProblemDetails
                {
                    Detail = ex.Message
                });

            default:
                var detail = _env.IsDevelopment() ? ex.ToString() : "An unexpected error occurred.";
                return (StatusCodes.Status500InternalServerError, "Server error", new ProblemDetails
                {
                    Detail = detail
                });
        }
    }
}
