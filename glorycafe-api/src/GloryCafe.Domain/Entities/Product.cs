using GloryCafe.Domain.Common;

namespace GloryCafe.Domain.Entities;

public class Product : BaseEntity
{
    /// <summary>
    /// Single source for the name length. The validator allowed 200 while
    /// the column held 150, so a 151-character name passed validation and
    /// then failed at the database — a 500 where the user should have got
    /// a 400. Both sides read this now, so they cannot drift again.
    /// (GC-007 · C3)
    /// </summary>
    public const int NameMaxLength = 150;

    public const int DescriptionMaxLength = 1000;

    public string Name { get; set; } = null!;
    public string Description { get; set; } = null!;
    public decimal Price { get; set; }

    /// <summary>
    /// The storage key, e.g. <c>products/4f3a….jpg</c> — not a URL. The
    /// public origin is deployment configuration and is composed on the
    /// way out, so that moving images behind another domain never means
    /// rewriting rows.
    /// </summary>
    public string? ImageStorageKey { get; set; }
    public bool IsAvailable { get; set; } = true;

    /// <summary>
    /// PostgreSQL's own row version (the <c>xmin</c> system column), used
    /// as a concurrency token. Not a column this project created and not
    /// one it writes: the database bumps it on every UPDATE.
    ///
    /// It exists so that two people editing the same product cannot
    /// silently overwrite each other. (GC-007 · C2)
    /// </summary>
    public uint Version { get; set; }

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
}
