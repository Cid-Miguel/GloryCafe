using MediatR;

namespace GloryCafe.Application.Shop.Queries.GetShopStatus;

public record GetShopStatusQuery : IRequest<ShopStatusDto>;

/// <summary>
/// Lets the storefront tell a customer the cafe is shut before they fill
/// a cart, instead of letting the server reject the pickup time at the
/// last step. The server remains the authority — this is courtesy, not
/// enforcement. (GC-007 · C7)
///
/// There are two independent reasons the cafe may not take an order: the
/// clock, and the barista. Both are reported, and
/// <see cref="IsAcceptingOrders"/> combines them so no caller has to.
/// </summary>
public record ShopStatusDto(
    bool IsOpenNow,
    /// <summary>Brisbane wall-clock, so the UI never has to guess a timezone.</summary>
    DateTime BusinessTimeNow,
    string? OpensAt,
    string? ClosesAt,
    string? LastOrderAt,
    /// <summary>Present when closed: why, in words a customer can read.</summary>
    string? ClosedReason,
    /// <summary>The barista stopped taking orders by hand.</summary>
    bool OrdersPaused,
    /// <summary>Public text for the pause. Null when none was given.</summary>
    string? PauseReason,
    /// <summary>
    /// The single question a caller actually has. Derived here rather than
    /// left to each consumer: the storefront banner, the checkout gate and
    /// anything added later must not each recompute it and drift apart.
    /// </summary>
    bool IsAcceptingOrders);
