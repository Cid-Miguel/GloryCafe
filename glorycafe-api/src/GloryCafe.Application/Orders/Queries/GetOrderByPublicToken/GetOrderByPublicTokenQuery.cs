using GloryCafe.Domain.Enums;
using MediatR;

namespace GloryCafe.Application.Orders.Queries.GetOrderByPublicToken;

public record GetOrderByPublicTokenQuery(string Token) : IRequest<PublicOrderDto>;

/// <summary>
/// What an anonymous holder of the token may see.
///
/// Carries NO personal data at all — no name, phone or email. The token
/// travels in a URL: it lands in browser history, gets pasted into
/// chats, and may reach a proxy log, so everything reachable with it
/// must be safe to leak. An earlier version kept the first name so the
/// page could greet the customer; that convenience is not worth
/// qualifying the guarantee, and the page now simply says thanks.
/// (GC-007 · C10)
/// </summary>
public record PublicOrderDto(
    string PublicToken,
    DateOnly OrderDate,
    int DailyOrderNumber,
    DateTime EstimatedPickupTime,
    OrderStatus Status,
    decimal TotalAmount,
    DateTime CreatedAt,
    IReadOnlyList<PublicOrderItemDto> Items);

public record PublicOrderItemDto(
    string ProductNameSnapshot,
    decimal UnitPrice,
    int Quantity);
