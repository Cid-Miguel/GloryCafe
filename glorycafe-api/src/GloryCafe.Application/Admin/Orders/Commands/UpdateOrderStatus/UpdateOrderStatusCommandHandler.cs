using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Notifications;
using GloryCafe.Domain.Entities;
using MediatR;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Application.Admin.Orders.Commands.UpdateOrderStatus;

public class UpdateOrderStatusCommandHandler : IRequestHandler<UpdateOrderStatusCommand>
{
    private readonly IApplicationDbContext _db;
    private readonly IOrderNotificationService _notifications;
    private readonly IClock _clock;
    private readonly ILogger<UpdateOrderStatusCommandHandler> _logger;

    public UpdateOrderStatusCommandHandler(
        IApplicationDbContext db,
        IOrderNotificationService notifications,
        IClock clock,
        ILogger<UpdateOrderStatusCommandHandler> logger)
    {
        _db = db;
        _notifications = notifications;
        _clock = clock;
        _logger = logger;
    }

    public async Task Handle(UpdateOrderStatusCommand request, CancellationToken cancellationToken)
    {
        var order = await _db.Orders.FindAsync(new object[] { request.Id }, cancellationToken);
        if (order is null)
            throw new NotFoundException(nameof(Order), request.Id);

        // The lifecycle itself lives on the entity now; this handler only
        // translates a domain rule into the transport's vocabulary.
        try
        {
            order.TransitionTo(request.NewStatus);
        }
        catch (InvalidOrderTransitionException ex)
        {
            throw new ConflictException(ex.Message);
        }

        await _db.SaveChangesAsync(cancellationToken);

        await TryNotifyCustomerAsync(order, cancellationToken);
    }

    /// <summary>
    /// Best-effort, and after the commit, for the same reason the
    /// create path is (GC-007 · C1) — with one that matters more here.
    ///
    /// The transition is already durable. If a SignalR failure surfaced
    /// as an error, the barista would see the tap fail on a status that
    /// did change, and tap again: the second tap is Preparing -> Ready on
    /// an order already Ready, which the entity rejects with a 409. So
    /// the visible result of a dropped notification would be a confusing
    /// conflict on the busiest device in the building.
    /// (GC-007 · C9)
    /// </summary>
    private async Task TryNotifyCustomerAsync(Order order, CancellationToken cancellationToken)
    {
        try
        {
            await _notifications.NotifyOrderStatusChangedAsync(
                order.PublicToken,
                new OrderStatusChangedNotification(order.Status, _clock.UtcNow),
                cancellationToken);
        }
        catch (Exception ex)
        {
            // The token is the customer's capability and is deliberately
            // absent from this line; the order id is what makes it
            // actionable. (GC-007 · S8)
            _logger.LogError(
                ex,
                "Order {OrderId} status notification failed to send",
                order.Id);
        }
    }
}
