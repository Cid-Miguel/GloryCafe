using GloryCafe.Domain.Common;

namespace GloryCafe.Domain.Entities;

/// <summary>
/// Operational state the cafe changes during a shift, as opposed to the
/// trading hours in configuration, which change between shifts.
///
/// One row. It lives in the database rather than in configuration or in
/// memory for a reason worth stating: configuration would need a redeploy
/// to press a panic button, and memory would mean a redeploy silently
/// resumes ordering — the most expensive way this feature could fail.
/// </summary>
public class ShopSettings : BaseEntity
{
    /// <summary>
    /// The barista's stop tap. Blocks NEW orders only; everything already
    /// placed continues through its lifecycle untouched.
    /// </summary>
    public bool OrdersPaused { get; set; }

    /// <summary>
    /// Shown to customers, so it is public text. Optional — the banner has
    /// a sensible default when the barista is too busy to type one, which
    /// is exactly when this gets used.
    /// </summary>
    public string? PausedReason { get; set; }

    /// <summary>
    /// When the current pause began. Null whenever OrdersPaused is false.
    /// The admin banner shows it, because "paused since 08:14" is what
    /// makes someone notice it has been on for three hours.
    /// </summary>
    public DateTime? PausedAt { get; set; }
}
