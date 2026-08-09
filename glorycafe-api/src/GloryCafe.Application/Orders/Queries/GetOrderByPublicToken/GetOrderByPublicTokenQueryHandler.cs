using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Orders.Queries.GetOrderByPublicToken;

public class GetOrderByPublicTokenQueryHandler
    : IRequestHandler<GetOrderByPublicTokenQuery, PublicOrderDto>
{
    private readonly IApplicationDbContext _db;

    public GetOrderByPublicTokenQueryHandler(IApplicationDbContext db) => _db = db;

    public async Task<PublicOrderDto> Handle(
        GetOrderByPublicTokenQuery request,
        CancellationToken cancellationToken)
    {
        // Projected, not loaded-then-mapped: no customer column is ever
        // selected, so personal data cannot reach the wire through a
        // later refactor of the DTO.
        var order = await _db.Orders
            .AsNoTracking()
            .Where(o => o.PublicToken == request.Token)
            .Select(o => new PublicOrderDto(
                o.PublicToken,
                o.OrderDate,
                o.DailyOrderNumber,
                o.EstimatedPickupTime,
                o.Status,
                o.TotalAmount,
                o.CreatedAt,
                o.Items
                    .OrderBy(i => i.Id)
                    .Select(i => new PublicOrderItemDto(
                        i.ProductNameSnapshot,
                        i.UnitPrice,
                        i.Quantity))
                    .ToList()))
            .FirstOrDefaultAsync(cancellationToken);

        // Same 404 for "no such token" and "malformed token": the
        // endpoint is anonymous and rate-limited, and distinguishing the
        // two would tell someone probing tokens that they were close.
        //
        // The token is deliberately absent from the message. It is the
        // only credential this endpoint has, and an exception message ends
        // up in the log, in the Sentry event and in its stack trace —
        // three places a redactor working on URLs will never reach.
        return order ?? throw new NotFoundException("No order matches that link.");
    }
}
