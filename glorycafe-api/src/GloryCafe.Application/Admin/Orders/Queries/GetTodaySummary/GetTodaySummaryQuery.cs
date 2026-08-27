using MediatR;

namespace GloryCafe.Application.Admin.Orders.Queries.GetTodaySummary;

/// <summary>
/// The one line the owner actually reads.
///
/// Deliberately not a dashboard. `DECISIONS.md` D-005 puts charts on the
/// never list; what a cafe owner wants at 11am is how the morning went, in
/// numbers small enough to take in without stopping.
/// </summary>
public record GetTodaySummaryQuery : IRequest<TodaySummaryDto>;

/// <param name="Date">
/// The business date these numbers cover, in Brisbane. Returned rather
/// than assumed, because "today" on a server in UTC is a different day for
/// ten hours of every one. (GC-007 · C8)
/// </param>
/// <param name="OrderCount">Orders PLACED today, whatever became of them.</param>
/// <param name="Total">
/// What those orders came to. With payment at the counter this is what was
/// ordered, not what was collected — <paramref name="Outstanding"/> is the
/// difference between the two.
/// </param>
/// <param name="Outstanding">Placed today and not yet handed over.</param>
public record TodaySummaryDto(
    DateOnly Date,
    int OrderCount,
    decimal Total,
    int Outstanding);
