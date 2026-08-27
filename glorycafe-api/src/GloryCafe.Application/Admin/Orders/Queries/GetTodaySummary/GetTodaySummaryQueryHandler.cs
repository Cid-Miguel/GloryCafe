using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Admin.Orders.Queries.GetTodaySummary;

public class GetTodaySummaryQueryHandler
    : IRequestHandler<GetTodaySummaryQuery, TodaySummaryDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IClock _clock;

    public GetTodaySummaryQueryHandler(IApplicationDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<TodaySummaryDto> Handle(
        GetTodaySummaryQuery request,
        CancellationToken cancellationToken)
    {
        // The cafe's date, not the server's. OrderDate is already stored in
        // business time by the create handler, so comparing against this is
        // the whole timezone story — reaching for DateTime.UtcNow.Date here
        // would report the wrong day for the ten hours a night when
        // Brisbane and UTC disagree. (GC-007 · C8)
        var today = _clock.TodayInBusinessTimeZone;

        // One round trip. Grouping by a constant collapses the whole day to
        // a single row rather than pulling orders back to count them.
        var totals = await _db.Orders
            .AsNoTracking()
            .Where(o => o.OrderDate == today)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                OrderCount = g.Count(),
                Total = g.Sum(o => o.TotalAmount),
                Outstanding = g.Count(o => o.Status != OrderStatus.Completed),
            })
            .FirstOrDefaultAsync(cancellationToken);

        // No orders yet is the normal state at 05:31, not an error.
        return totals is null
            ? new TodaySummaryDto(today, 0, 0m, 0)
            : new TodaySummaryDto(today, totals.OrderCount, totals.Total, totals.Outstanding);
    }
}
