namespace GloryCafe.Infrastructure.Storage;

/// <summary>Which <see cref="Application.Common.Interfaces.IFileStorage"/> backs the app.</summary>
public enum StorageProvider
{
    /// <summary>Disk under the web root. Development only — see the guard in DependencyInjection.</summary>
    Local,

    /// <summary>Cloudflare R2 over the S3 API.</summary>
    R2,
}

public class StorageSettings
{
    public const string SectionName = "Storage";

    /// <summary>"local" or "r2".</summary>
    public string? Provider { get; set; }

    /// <summary>
    /// Absolute origin and prefix the stored keys hang off, e.g.
    /// <c>http://localhost:5089/uploads</c> in development or the bucket's
    /// public domain in production. This is the one value to change when
    /// images move behind a real domain — no database row mentions it.
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    public R2Settings R2 { get; set; } = new();
}

/// <summary>
/// Cloudflare R2 over the S3 API. None of this belongs in a committed
/// file: the endpoint carries the Cloudflare account id and the keys are
/// secrets. Supply them through user secrets locally and environment
/// variables in production (<c>Storage__R2__BucketName</c> and friends).
/// </summary>
public class R2Settings
{
    public string? BucketName { get; set; }

    /// <summary>The S3 API endpoint — where the app writes. Not the public read URL.</summary>
    public string? ServiceUrl { get; set; }

    public string? AccessKeyId { get; set; }

    public string? SecretAccessKey { get; set; }
}
