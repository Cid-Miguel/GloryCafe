using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.Application.Common.Shop;

/// <summary>
/// Decides whether a pickup time is one the cafe can actually honour.
/// Pure and clock-injected so the rule is testable without waiting for
/// a Tuesday. (GC-007 · C7)
/// </summary>
public static class PickupWindow
{
    public static PickupWindowResult Check(
        DateTime pickupUtc,
        OpeningHoursSettings hours,
        IClock clock)
    {
        // An unconfigured section means "hours unknown"; refusing every
        // order would be worse than the status quo, so the caller keeps
        // only the relative-window rules.
        if (hours.Days.Count == 0)
            return PickupWindowResult.Open();

        var local = clock.ToBusinessTime(pickupUtc);
        var date = DateOnly.FromDateTime(local);
        var time = TimeOnly.FromDateTime(local);

        if (hours.IsClosedOn(date))
            return PickupWindowResult.Closed("The cafe is closed on that date.");

        var day = hours.For(local.DayOfWeek);
        if (day is null)
            return PickupWindowResult.Closed($"The cafe is closed on {local.DayOfWeek}s.");

        var opens = day.OpensAt;
        var lastOrder = day.ClosesAt.AddMinutes(-hours.LastOrderMinutesBeforeClose);

        if (time < opens || time > lastOrder)
        {
            return PickupWindowResult.Closed(
                $"Pickup on {local.DayOfWeek}s must be between " +
                $"{opens:HH\\:mm} and {lastOrder:HH\\:mm} Brisbane time.");
        }

        return PickupWindowResult.Open();
    }
}

public record PickupWindowResult(bool IsWithinOpeningHours, string? Reason)
{
    public static PickupWindowResult Open() => new(true, null);

    public static PickupWindowResult Closed(string reason) => new(false, reason);
}
