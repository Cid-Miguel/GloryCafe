using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using MediatR;
using Microsoft.Extensions.Options;

namespace GloryCafe.Application.Shop.Queries.GetShopStatus;

public class GetShopStatusQueryHandler : IRequestHandler<GetShopStatusQuery, ShopStatusDto>
{
    private readonly IClock _clock;
    private readonly OpeningHoursSettings _hours;
    private readonly IShopAvailability _availability;

    public GetShopStatusQueryHandler(
        IClock clock,
        IOptions<OpeningHoursSettings> hours,
        IShopAvailability availability)
    {
        _clock = clock;
        _hours = hours.Value;
        _availability = availability;
    }

    public async Task<ShopStatusDto> Handle(
        GetShopStatusQuery request,
        CancellationToken cancellationToken)
    {
        // Read from the same source the order validator gates on, so the
        // page can never say "open" about a request the server will refuse.
        var pause = await _availability.GetAsync(cancellationToken);

        var now = _clock.ToBusinessTime(_clock.UtcNow);
        var today = DateOnly.FromDateTime(now);
        var time = TimeOnly.FromDateTime(now);

        // Unconfigured hours mean "unknown", and the validator lets orders
        // through in that case — so the banner must not claim the cafe is
        // shut. Reporting open keeps the two in agreement.
        if (_hours.Days.Count == 0)
            return Build(true, now, null, null, null, null, pause);

        if (_hours.IsClosedOn(today))
            return Build(false, now, null, null, null, "Closed today.", pause);

        var day = _hours.For(now.DayOfWeek);
        if (day is null)
            return Build(false, now, null, null, null, $"Closed on {now.DayOfWeek}s.", pause);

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

        return Build(
            isOpenNow: reason is null,
            now,
            opens.ToString("HH\\:mm"),
            closes.ToString("HH\\:mm"),
            lastOrder.ToString("HH\\:mm"),
            reason,
            pause);
    }

    /// <summary>
    /// One place where the two independent reasons are combined, so
    /// IsAcceptingOrders cannot disagree with its own parts.
    /// </summary>
    private static ShopStatusDto Build(
        bool isOpenNow,
        DateTime now,
        string? opensAt,
        string? closesAt,
        string? lastOrderAt,
        string? closedReason,
        OrderPauseState pause) =>
        new(
            IsOpenNow: isOpenNow,
            BusinessTimeNow: now,
            OpensAt: opensAt,
            ClosesAt: closesAt,
            LastOrderAt: lastOrderAt,
            ClosedReason: closedReason,
            OrdersPaused: pause.IsPaused,
            PauseReason: pause.Reason,
            IsAcceptingOrders: isOpenNow && !pause.IsPaused);
}
