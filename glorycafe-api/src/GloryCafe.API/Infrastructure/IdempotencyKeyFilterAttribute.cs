using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GloryCafe.Domain.Entities;
using GloryCafe.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.API.Infrastructure;

/// <summary>
/// Optional idempotency for unauthenticated endpoints that create money
/// (POST /api/orders). When the client sends an <c>Idempotency-Key</c>
/// header, a retried request replays the stored response instead of
/// creating a second order. Without the header the action runs normally.
/// (GC-007 · C1)
///
/// Protocol, per (endpoint, key):
///  - unknown key        → reserve row, run action, store the response
///  - completed + same payload hash  → replay stored response
///  - completed + different payload  → 409 (client reused a key)
///  - reserved but not completed     → 409 (original still in flight)
///  - action failed      → reservation deleted so the retry can execute
///
/// Rows accumulate ~1/order and nothing prunes them. At a cafe's volume
/// that is years away from mattering, which is why it keeps being
/// deferred — tracked in CURRENT-STATE.md §8 so it stops living only in
/// this comment.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotencyKeyFilterAttribute : Attribute, IAsyncActionFilter
{
    public const string HeaderName = "Idempotency-Key";
    private const int MaxKeyLength = 100;

    // Mirrors the API's wire format (camelCase + string enums) so the
    // stored body is byte-compatible with what the action would return.
    private static readonly JsonSerializerOptions SerializerOptions = CreateSerializerOptions();

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        var key = context.HttpContext.Request.Headers[HeaderName].ToString().Trim();

        if (string.IsNullOrEmpty(key))
        {
            await next();
            return;
        }

        if (key.Length > MaxKeyLength)
        {
            context.Result = Problem(
                context,
                StatusCodes.Status400BadRequest,
                "Invalid Idempotency-Key",
                $"Idempotency-Key must be at most {MaxKeyLength} characters.");
            return;
        }

        var endpoint = $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";
        var requestHash = HashArguments(context.ActionArguments);
        var scopeFactory = context.HttpContext.RequestServices
            .GetRequiredService<IServiceScopeFactory>();

        // The reservation runs in its own scope so its DbContext cannot be
        // poisoned by whatever the action later does to the request-scoped one.
        var existing = await TryReserveAsync(scopeFactory, endpoint, key, requestHash);

        if (existing is not null)
        {
            context.Result = ReplayOrConflict(context, existing, requestHash);
            return;
        }

        ActionExecutedContext executed;

        // Only the action itself is covered by the release-on-failure path.
        // Anything after it runs when the order may already be committed,
        // and must never turn that success into an error or free the key.
        try
        {
            executed = await next();
        }
        catch
        {
            await ReleaseAsync(scopeFactory, endpoint, key);
            throw;
        }

        if (executed.Exception is null && executed.Result is ObjectResult
            {
                StatusCode: null or (>= 200 and < 300)
            } objectResult)
        {
            await TryCompleteAsync(context, scopeFactory, endpoint, key, objectResult);
        }
        else
        {
            // Non-2xx or the action threw: nothing was created, so release
            // the key and let a corrected retry execute normally.
            await ReleaseAsync(scopeFactory, endpoint, key);
        }
    }

    /// <summary>
    /// Stores the response best-effort. By this point the order is
    /// committed and the 201 is already formed, so a failure here must
    /// neither propagate nor release the reservation:
    ///  - propagating would return 500 for an order that exists, inviting
    ///    the very retry this filter prevents;
    ///  - releasing would let that retry create a second order.
    /// The reservation is therefore left incomplete, and a retry gets 409
    /// instead. Inconvenient, but never a duplicate.
    /// </summary>
    private static async Task TryCompleteAsync(
        ActionExecutingContext context,
        IServiceScopeFactory scopeFactory,
        string endpoint,
        string key,
        ObjectResult result)
    {
        try
        {
            await CompleteAsync(scopeFactory, endpoint, key, result);
        }
        catch (Exception ex)
        {
            context.HttpContext.RequestServices
                .GetRequiredService<ILogger<IdempotencyKeyFilterAttribute>>()
                .LogError(
                    ex,
                    "Failed to store the idempotent response for {Endpoint} key {IdempotencyKey}. "
                    + "The reservation stays incomplete, so a retry receives 409 rather than "
                    + "creating a duplicate.",
                    endpoint,
                    key);
        }
    }

    /// <summary>
    /// Inserts the reservation row. Returns null when this request now owns
    /// the key, or the pre-existing record when someone got there first
    /// (either a completed original or one still in flight).
    /// </summary>
    private static async Task<IdempotencyRecord?> TryReserveAsync(
        IServiceScopeFactory scopeFactory,
        string endpoint,
        string key,
        string requestHash)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var existing = await db.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Endpoint == endpoint && r.Key == key);

        if (existing is not null)
            return existing;

        db.IdempotencyRecords.Add(new IdempotencyRecord
        {
            Key = key,
            Endpoint = endpoint,
            RequestHash = requestHash,
            CreatedAt = DateTime.UtcNow,
        });

        try
        {
            await db.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateException)
        {
            // Lost the race on the unique (endpoint, key) index — a
            // concurrent request reserved it between our read and write.
            return await db.IdempotencyRecords
                .AsNoTracking()
                .FirstAsync(r => r.Endpoint == endpoint && r.Key == key);
        }
    }

    private static IActionResult ReplayOrConflict(
        ActionExecutingContext context,
        IdempotencyRecord record,
        string requestHash)
    {
        if (record.RequestHash != requestHash)
        {
            return Problem(
                context,
                StatusCodes.Status409Conflict,
                "Idempotency-Key reuse",
                "This Idempotency-Key was already used with a different request payload.");
        }

        if (record.ResponseStatusCode is null)
        {
            // Either the original is genuinely still running, or it
            // succeeded and storing its response failed (see
            // TryCompleteAsync). Both are safer as a conflict than as a
            // second order; the admin board is the source of truth.
            return Problem(
                context,
                StatusCodes.Status409Conflict,
                "Request in progress",
                "A request with this Idempotency-Key is already being processed. "
                + "Retry shortly, or check whether the order was placed before retrying.");
        }

        return new ContentResult
        {
            Content = record.ResponseBody,
            ContentType = "application/json",
            StatusCode = record.ResponseStatusCode,
        };
    }

    private static async Task CompleteAsync(
        IServiceScopeFactory scopeFactory,
        string endpoint,
        string key,
        ObjectResult result)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.IdempotencyRecords
            .Where(r => r.Endpoint == endpoint && r.Key == key)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(r => r.ResponseStatusCode, result.StatusCode ?? StatusCodes.Status200OK)
                .SetProperty(r => r.ResponseBody, JsonSerializer.Serialize(result.Value, SerializerOptions))
                .SetProperty(r => r.CompletedAt, DateTime.UtcNow));
    }

    private static async Task ReleaseAsync(
        IServiceScopeFactory scopeFactory,
        string endpoint,
        string key)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.IdempotencyRecords
            .Where(r => r.Endpoint == endpoint && r.Key == key && r.CompletedAt == null)
            .ExecuteDeleteAsync();
    }

    /// <summary>
    /// Hashes the model-bound action arguments rather than the raw body:
    /// the stream is already consumed by binding, and our own
    /// serialization of the bound DTO is deterministic.
    ///
    /// Infrastructure arguments are skipped — a CancellationToken is not
    /// part of the payload and cannot be serialized at all.
    /// </summary>
    private static string HashArguments(IDictionary<string, object?> arguments)
    {
        var payload = arguments
            .Where(kv => kv.Value is not CancellationToken)
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .ToDictionary(kv => kv.Key, kv => kv.Value);

        var canonical = JsonSerializer.Serialize(payload, SerializerOptions);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();
    }

    private static IActionResult Problem(
        ActionExecutingContext context,
        int statusCode,
        string title,
        string detail)
        => new ObjectResult(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Type = $"https://httpstatuses.io/{statusCode}",
            Instance = context.HttpContext.Request.Path,
        })
        {
            StatusCode = statusCode,
        };

    private static JsonSerializerOptions CreateSerializerOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
