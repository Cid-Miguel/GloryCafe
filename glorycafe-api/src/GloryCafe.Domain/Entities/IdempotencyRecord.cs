using GloryCafe.Domain.Common;

namespace GloryCafe.Domain.Entities;

/// <summary>
/// One row per client-supplied Idempotency-Key. Reserved before the
/// request executes and completed with the serialized response after it
/// succeeds, so a network-level retry replays the stored response
/// instead of creating a second order. (GC-007 · C1)
/// </summary>
public class IdempotencyRecord : BaseEntity
{
    /// <summary>Client-supplied Idempotency-Key header value.</summary>
    public string Key { get; set; } = null!;

    /// <summary>Method + path, e.g. "POST /api/orders". Scopes the key.</summary>
    public string Endpoint { get; set; } = null!;

    /// <summary>
    /// SHA-256 (hex) of the bound request payload. A reused key with a
    /// different payload is a client bug and is rejected with 409.
    /// </summary>
    public string RequestHash { get; set; } = null!;

    /// <summary>Null while the original request is still in flight.</summary>
    public int? ResponseStatusCode { get; set; }

    /// <summary>Serialized JSON of the original successful response.</summary>
    public string? ResponseBody { get; set; }

    public DateTime? CompletedAt { get; set; }
}
