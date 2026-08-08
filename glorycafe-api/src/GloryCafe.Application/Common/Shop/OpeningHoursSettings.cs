using System.Globalization;

namespace GloryCafe.Application.Common.Shop;

/// <summary>
/// The cafe's trading hours, in Brisbane wall-clock time. Configured
/// rather than hardcoded because a cafe changes its hours (public
/// holidays, a slow winter) far more often than it redeploys.
/// (GC-007 · C7)
/// </summary>
public class OpeningHoursSettings
{
    public const string SectionName = "Shop:OpeningHours";

    /// <summary>
    /// One entry per trading day. A day with no entry is closed, which
    /// is why the default below lists Monday–Saturday and omits Sunday:
    /// the About page already tells customers the cafe closes Sundays,
    /// and until now the server happily accepted a Sunday 3am pickup.
    /// </summary>
    public List<OpeningHoursDay> Days { get; set; } = new();

    /// <summary>
    /// Orders must be collected this many minutes before closing, so a
    /// customer cannot book a pickup nobody will be there to hand over.
    /// </summary>
    public int LastOrderMinutesBeforeClose { get; set; } = 15;

    /// <summary>Dates the cafe is shut regardless of the weekly pattern.</summary>
    public List<string> ClosedDates { get; set; } = new();

    public bool IsClosedOn(DateOnly date) =>
        ClosedDates.Any(d =>
            DateOnly.TryParse(d, CultureInfo.InvariantCulture, out var parsed) && parsed == date);

    public OpeningHoursDay? For(DayOfWeek day) =>
        Days.FirstOrDefault(d => d.Day == day);
}

public class OpeningHoursDay
{
    public DayOfWeek Day { get; set; }

    /// <summary>Inclusive, Brisbane wall-clock, "HH:mm".</summary>
    public string Opens { get; set; } = null!;

    /// <summary>Exclusive, Brisbane wall-clock, "HH:mm".</summary>
    public string Closes { get; set; } = null!;

    public TimeOnly OpensAt => TimeOnly.ParseExact(Opens, "HH:mm", CultureInfo.InvariantCulture);

    public TimeOnly ClosesAt => TimeOnly.ParseExact(Closes, "HH:mm", CultureInfo.InvariantCulture);
}
