using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Notifications;

namespace GloryCafe.ApiTests.Infrastructure;

/// <summary>
/// Stands in for SignalR so a test can see what the app tried to push,
/// or make the push fail.
///
/// Registered as a singleton by the tests that use it, because the
/// assertion happens on the test's thread after the request that
/// recorded it has finished on another.
/// </summary>
public sealed class RecordingOrderNotificationService : IOrderNotificationService
{
    private readonly List<OrderCreatedNotification> _created = new();
    private readonly List<StatusPush> _status = new();

    /// <summary>When set, every push throws instead of recording.</summary>
    public Exception? ThrowOnSend { get; set; }

    public IReadOnlyList<OrderCreatedNotification> Created
    {
        get { lock (_created) { return _created.ToArray(); } }
    }

    public IReadOnlyList<StatusPush> StatusPushes
    {
        get { lock (_status) { return _status.ToArray(); } }
    }

    public Task NotifyOrderCreatedAsync(
        OrderCreatedNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnSend is not null)
            throw ThrowOnSend;

        lock (_created) { _created.Add(notification); }
        return Task.CompletedTask;
    }

    public Task NotifyOrderStatusChangedAsync(
        string publicToken,
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnSend is not null)
            throw ThrowOnSend;

        lock (_status) { _status.Add(new StatusPush(publicToken, notification)); }
        return Task.CompletedTask;
    }

    public record StatusPush(string Token, OrderStatusChangedNotification Notification);
}
