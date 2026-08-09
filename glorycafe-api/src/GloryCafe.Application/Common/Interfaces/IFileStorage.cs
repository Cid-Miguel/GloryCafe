namespace GloryCafe.Application.Common.Interfaces;

/// <summary>
/// Stores binary assets and addresses them by <b>key</b>, never by URL.
/// A key looks like <c>products/4f3a….jpg</c>: a folder segment, a
/// generated name, an extension derived from the file's own bytes.
/// <para>
/// Keys, not URLs, because the public origin is deployment configuration
/// and a URL stored in the database is a URL that goes stale. See
/// <see cref="IImageUrlBuilder"/> for the composition.
/// </para>
/// </summary>
public interface IFileStorage
{
    /// <summary>Stores the content and returns its key.</summary>
    Task<string> SaveAsync(Stream content, string extension, string folder, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes the object with this key. Deleting something that is
    /// already gone is not an error — callers use this to clean up after
    /// a failure, where the object may never have been written.
    /// </summary>
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
}
