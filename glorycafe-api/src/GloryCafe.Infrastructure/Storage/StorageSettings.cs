namespace GloryCafe.Infrastructure.Storage;

public class StorageSettings
{
    public const string SectionName = "Storage";

    /// <summary>"local" today. "r2" arrives with the object store.</summary>
    public string? Provider { get; set; }

    /// <summary>
    /// Absolute origin and prefix the stored keys hang off, e.g.
    /// <c>http://localhost:5089/uploads</c> in development. This is the
    /// one value to change when images move behind a real domain — no
    /// database row mentions it.
    /// </summary>
    public string? PublicBaseUrl { get; set; }
}
