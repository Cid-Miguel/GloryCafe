using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using MediatR;
using Microsoft.Extensions.Options;

namespace GloryCafe.Application.Shop.Queries.GetShopStatus;

public class GetShopStatusQueryHandler : IRequestHandler<GetShopStatusQuery, ShopStatusDto>
{
    private readonly IClock _clock;
    private readonly OpeningHoursSettings _hours;

    public GetShopStatusQueryHandler(IClock clock, IOptions<OpeningHoursSettings> hours)
    {
        _clock = clock;
        _hours = hours.Value;
    }

    public Task<ShopStatusDto> Handle(
        GetShopStatusQuery request,
        CancellationToken cancellationToken)
    {
        var now = _clock.ToBusinessTime(_clock.UtcNow);
        var today = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);

        // Unconfigured hours mean "unknown", and the validator lets orders
        // through in that case — so the banner must not claim the cafe is
        // shut. Reporting open keeps the two in agreement.
        if (_hours.Days.Count == 0)
            return Task.FromResult(new ShopStatusDto(true, now, null, null, null, null));

        if (_hours.IsClosedOn(today))
            return Task.FromResult(new ShopStatusDto(
                false, now, null, null, null, "Closed today."));

        var day = _hours.For(now.DayOfWeek);
        if (day is null)
            return Task.FromResult(new ShopStatusDto(
                false, now, null, null, null, $"Closed on {now.DayOfWeek}s."));

        var opens = day.OpensAt;
        var closes = day.ClosesAt;
        var lastOrder = closes.AddMinutes(-_hours.LastOrderMinutesBeforeClose);

        var reason = time < opens
            ? $"Opens at {opens:HH\\:mm}."
            : time >= closes
                ? "Closed for today."
                : time > lastOrder
                    ? $"Last orders were at {lastOrder:HH\\:mm}."
                    : null;

        return Task.FromResult(new ShopStatusDto(
            IsOpenNow: reason is null,
            BusinessTimeNow: now,
            OpensAt: opens.ToString("HH\\:mm"),
            ClosesAt: closes.ToString("HH\\:mm"),
            LastOrderAt: lastOrder.ToString("HH\\:mm"),
            ClosedReason: reason));
    }
}
