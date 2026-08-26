using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Notifications;

namespace GloryCafe.IntegrationTests.Fakes;

/// <summary>
/// Collects real-time notifications instead of pushing them over SignalR. No
/// hub, transport or connected client is involved.
/// </summary>
public sealed class FakeOrderNotificationService : IOrderNotificationService
{
    private readonly List<OrderCreatedNotification> _sent = new();
    private readonly List<(string Token, OrderStatusChangedNotification Notification)> _statusSent = new();

    /// <summary>
    /// When set, every send throws. Both notification paths are meant to
    /// be best-effort, and a promise that nothing was ever made to break
    /// is not a promise that has been tested.
    /// </summary>
    public Exception? ThrowOnSend { get; set; }

    public IReadOnlyList<OrderCreatedNotification> Sent
    {
        get
        {
            lock (_sent)
            {
                return _sent.ToArray();
            }
        }
    }

    public IReadOnlyList<(string Token, OrderStatusChangedNotification Notification)> StatusSent
    {
        get
        {
            lock (_statusSent)
            {
                return _statusSent.ToArray();
            }
        }
    }

    public Task NotifyOrderCreatedAsync(
        OrderCreatedNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnSend is not null)
            throw ThrowOnSend;

        lock (_sent)
        {
            _sent.Add(notification);
        }

        return Task.CompletedTask;
    }

    public Task NotifyOrderStatusChangedAsync(
        string publicToken,
        OrderStatusChangedNotification notification,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnSend is not null)
            throw ThrowOnSend;

        lock (_statusSent)
        {
            _statusSent.Add((publicToken, notification));
        }

        return Task.CompletedTask;
    }
}
