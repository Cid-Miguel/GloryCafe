using GloryCafe.Application.Common.Notifications;

namespace GloryCafe.Application.Common.Interfaces;

public interface IOrderNotificationService
{
    Task NotifyOrderCreatedAsync(OrderCreatedNotification notification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the one customer waiting on <paramref name="publicToken"/>
    /// that their order moved.
    ///
    /// The token is a separate argument rather than a field on the
    /// notification because it plays a different role: it addresses the
    /// delivery, and never travels inside the payload.
    /// </summary>
    Task NotifyOrderStatusChangedAsync(
        string publicToken,
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken = default);
}
