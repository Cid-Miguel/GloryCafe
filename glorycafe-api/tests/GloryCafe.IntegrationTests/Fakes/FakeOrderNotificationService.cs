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

    public Task NotifyOrderCreatedAsync(
        OrderCreatedNotification notification,
        CancellationToken cancellationToken = default)
    {
        lock (_sent)
        {
            _sent.Add(notification);
        }

        return Task.CompletedTask;
    }
}
