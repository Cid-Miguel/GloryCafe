using GloryCafe.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Infrastructure.Storage;

/// <summary>
/// Writes under <c>wwwroot/uploads</c> and returns the key relative to
/// that root. Development only: the filesystem is ephemeral on every
/// platform this deploys to, so an image written here does not survive a
/// redeploy.
/// </summary>
public class LocalFileStorage : IFileStorage
{
    private const string UploadsFolder = "uploads";

    private readonly string _webRootPath;
    private readonly ILogger<LocalFileStorage> _logger;

    public LocalFileStorage(string webRootPath, ILogger<LocalFileStorage> logger)
    {
        _webRootPath = webRootPath;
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

        var folderAbsolute = Path.Combine(_webRootPath, UploadsFolder, safeFolder);
        Directory.CreateDirectory(folderAbsolute);

        var fileName = $"{Guid.NewGuid():N}{safeExtension}";
        var absolutePath = Path.Combine(folderAbsolute, fileName);

        await using (var fs = new FileStream(absolutePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await content.CopyToAsync(fs, cancellationToken);
        }

        return $"{safeFolder}/{fileName}";
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return Task.CompletedTask;

        var uploadsRoot = Path.GetFullPath(Path.Combine(_webRootPath, UploadsFolder));
        var candidate = Path.Combine(uploadsRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
        var resolved = Path.GetFullPath(candidate);

        // The key reaches here from the database, so it is only as
        // trustworthy as whatever wrote it. Containment is re-checked
        // rather than assumed.
        if (!resolved.StartsWith(uploadsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Refused to delete a path outside the uploads root: {Path}", resolved);
            return Task.CompletedTask;
        }

        try
        {
            if (File.Exists(resolved))
                File.Delete(resolved);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete file {Path}", resolved);
        }

        return Task.CompletedTask;
    }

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
