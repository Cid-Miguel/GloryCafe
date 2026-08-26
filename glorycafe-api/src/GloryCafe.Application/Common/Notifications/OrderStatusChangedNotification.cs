using GloryCafe.Domain.Enums;

namespace GloryCafe.Application.Common.Notifications;

/// <summary>
/// What a customer holding an order's public token is told when the
/// barista moves that order along.
///
/// Deliberately tiny, and deliberately without the token. The token is
/// the *address* this is delivered to, not part of the message — the
/// client already knows its own, and a capability that is echoed back
/// inside a payload is a capability that ends up in one more log.
///
/// No personal data either, for the same reason
/// <see cref="Orders.Queries.GetOrderByPublicToken.PublicOrderDto"/> has
/// none: everything reachable with this token must be safe to leak,
/// because the token travels in a URL that gets pasted into chats.
/// (GC-007 · C9)
/// </summary>
public record OrderStatusChangedNotification(OrderStatus Status, DateTime ChangedAt);
