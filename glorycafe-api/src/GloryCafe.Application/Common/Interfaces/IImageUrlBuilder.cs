namespace GloryCafe.Application.Common.Interfaces;

/// <summary>
/// Turns a stored image key into the absolute URL a browser can fetch.
/// <para>
/// The database holds keys (<c>products/4f3a….jpg</c>), never URLs. The
/// public origin is deployment configuration — local static files today,
/// an object-store domain later — and baking it into rows would mean
/// rewriting every row the day the domain changes. It is composed on the
/// way out instead.
/// </para>
/// </summary>
public interface IImageUrlBuilder
{
    /// <summary>
    /// The public origin and path prefix, with no trailing slash.
    /// Exposed for EF projections, which cannot call a method.
    /// </summary>
    string PublicBaseUrl { get; }

    /// <summary>Null in, null out: a product without an image.</summary>
    string? ToPublicUrl(string? storageKey);
}
