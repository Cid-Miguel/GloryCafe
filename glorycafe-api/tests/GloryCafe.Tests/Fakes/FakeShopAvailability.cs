using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.Tests.Fakes;

/// <summary>
/// The pause state, without a database. Defaults to running, so a test
/// that does not care about pausing reads exactly as it did before the
/// rule existed.
/// </summary>
public sealed class FakeShopAvailability : IShopAvailability
{
    private OrderPauseState _state = OrderPauseState.Running();

    public static FakeShopAvailability Running() => new();

    public static FakeShopAvailability PausedWith(string? reason) =>
        new() { _state = new OrderPauseState(true, reason, DateTime.UtcNow) };

    public Task<OrderPauseState> GetAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_state);

    public Task<OrderPauseState> SetAsync(
        bool paused,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        _state = paused
            ? new OrderPauseState(true, reason, DateTime.UtcNow)
            : OrderPauseState.Running();

        return Task.FromResult(_state);
    }
}
