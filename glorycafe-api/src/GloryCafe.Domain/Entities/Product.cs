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
    public string? ImageUrl { get; set; }
    public bool IsAvailable { get; set; } = true;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
}
