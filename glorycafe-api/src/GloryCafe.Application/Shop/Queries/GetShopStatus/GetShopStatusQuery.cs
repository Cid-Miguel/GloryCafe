using MediatR;

namespace GloryCafe.Application.Shop.Queries.GetShopStatus;

public record GetShopStatusQuery : IRequest<ShopStatusDto>;

/// <summary>
/// Lets the storefront tell a customer the cafe is shut before they fill
/// a cart, instead of letting the server reject the pickup time at the
/// last step. The server remains the authority — this is courtesy, not
/// enforcement. (GC-007 · C7)
/// </summary>
public record ShopStatusDto(
    bool IsOpenNow,
    /// <summary>Brisbane wall-clock, so the UI never has to guess a timezone.</summary>
    DateTime BusinessTimeNow,
    string? OpensAt,
    string? ClosesAt,
    string? LastOrderAt,
    /// <summary>Present when closed: why, in words a customer can read.</summary>
    string? ClosedReason);
