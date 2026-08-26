using GloryCafe.API.Hubs;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Notifications;
using Microsoft.AspNetCore.SignalR;

namespace GloryCafe.API.Realtime;

public class SignalROrderNotificationService : IOrderNotificationService
{
    private readonly IHubContext<OrdersHub> _hubContext;
    private readonly IHubContext<OrderStatusHub> _statusHubContext;

    public SignalROrderNotificationService(
        IHubContext<OrdersHub> hubContext,
        IHubContext<OrderStatusHub> statusHubContext)
    {
        _hubContext = hubContext;
        _statusHubContext = statusHubContext;
    }

    public Task NotifyOrderCreatedAsync(OrderCreatedNotification notification, CancellationToken cancellationToken = default)
    {
        return _hubContext.Clients.All.SendAsync(OrdersHub.OrderCreatedEvent, notification, cancellationToken);
    }

    /// <summary>
    /// Delivered to a group of, at most, the devices holding this one
    /// token — never to <c>Clients.All</c>. Getting that wrong would push
    /// every order's progress to every customer watching any order.
    /// </summary>
    public Task NotifyOrderStatusChangedAsync(
        string publicToken,
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken = default)
    {
        return _statusHubContext.Clients
            .Group(OrderStatusHub.GroupFor(publicToken))
            .SendAsync(OrderStatusHub.StatusChangedEvent, notification, cancellationToken);
    }
}
