using Amazon.S3;
using Amazon.S3.Model;
using GloryCafe.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Infrastructure.Storage;

/// <summary>
/// Cloudflare R2 through the S3 API.
/// <para>
/// Objects are addressed by the same key shape <see cref="LocalFileStorage"/>
/// produces, so nothing above this layer knows which one is in use. The
/// bucket is read publicly over its own domain; this client only ever
/// writes and deletes.
/// </para>
/// </summary>
public class R2FileStorage : IFileStorage
{
    private readonly IAmazonS3 _client;
    private readonly string _bucketName;
    private readonly ILogger<R2FileStorage> _logger;

    public R2FileStorage(IAmazonS3 client, string bucketName, ILogger<R2FileStorage> logger)
    {
        _client = client;
        _bucketName = bucketName;
        _logger = logger;
    }

    public async Task<string> SaveAsync(
        Stream content,
        string extension,
        string folder,
        CancellationToken cancellationToken = default)
    {
        var safeFolder = SanitizeSegment(folder);
        var safeExtension = SanitizeExtension(extension);
        var key = $"{safeFolder}/{Guid.NewGuid():N}{safeExtension}";

        var request = new PutObjectRequest
        {
            BucketName = _bucketName,
            Key = key,
            InputStream = content,
            // Without this the object is served as
            // application/octet-stream and the browser downloads the photo
            // instead of rendering it. The extension is derived from the
            // file's own bytes upstream, so it is safe to map from.
            ContentType = ContentTypeFor(safeExtension),
            DisablePayloadSigning = true,
        };

        await _client.PutObjectAsync(request, cancellationToken);

        return key;
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return;

        try
        {
            await _client.DeleteObjectAsync(
                new DeleteObjectRequest { BucketName = _bucketName, Key = storageKey },
                cancellationToken);
        }
        catch (AmazonS3Exception ex)
        {
            // Deleting is cleanup, never the point of the request: the
            // caller is either replacing an image or unwinding a failed
            // upload. Failing here would turn a successful operation into
            // an error and leave the caller with nothing to do about it.
            _logger.LogWarning(
                ex, "Failed to delete object {Key} from bucket {Bucket}", storageKey, _bucketName);
        }
    }

    private static string ContentTypeFor(string extension) => extension switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "application/octet-stream",
    };

    private static string SanitizeSegment(string segment)
    {
        if (string.IsNullOrWhiteSpace(segment))
            throw new ArgumentException("Folder must not be empty.", nameof(segment));

        foreach (var ch in segment)
        {
            if (!(char.IsLetterOrDigit(ch) || ch is '-' or '_'))
                throw new ArgumentException("Folder may only contain alphanumerics, '-' or '_'.", nameof(segment));
        }

        return segment.ToLowerInvariant();
    }

    private static string SanitizeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
            throw new ArgumentException("Extension must not be empty.", nameof(extension));

        var ext = extension.StartsWith('.') ? extension : "." + extension;
        ext = ext.ToLowerInvariant();

        foreach (var ch in ext.AsSpan(1))
        {
            if (!char.IsLetterOrDigit(ch))
                throw new ArgumentException("Extension may only contain alphanumerics.", nameof(extension));
        }

        return ext;
    }
}
