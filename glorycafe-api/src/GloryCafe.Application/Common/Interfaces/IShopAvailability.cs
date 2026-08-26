namespace GloryCafe.Application.Common.Interfaces;

/// <summary>
/// Whether the cafe is taking orders right now, as a deliberate act
/// rather than as a consequence of the clock.
///
/// Behind an interface for the same reason <see cref="IClock"/> is: the
/// order validator and the public status query must answer from ONE
/// source. A rule re-implemented at two call sites is a rule that
/// eventually disagrees with itself — and the two disagreeing here means
/// a customer is told the cafe is open by the page that then refuses
/// their order.
/// </summary>
public interface IShopAvailability
{
    Task<OrderPauseState> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Idempotent by design: pausing what is already paused is the same
    /// state, not a conflict. A barista hitting the button twice in a
    /// rush must not meet an error.
    /// </summary>
    Task<OrderPauseState> SetAsync(
        bool paused,
        string? reason,
        CancellationToken cancellationToken = default);
}

/// <param name="IsPaused">True while the cafe has stopped taking orders.</param>
/// <param name="Reason">Public text shown to customers. Null when none was given.</param>
/// <param name="Since">When the current pause began; null when not paused.</param>
public record OrderPauseState(bool IsPaused, string? Reason, DateTime? Since)
{
    public static OrderPauseState Running() => new(false, null, null);
}
