using MediatR;

namespace GloryCafe.Application.Orders.Commands.CreateOrder;

public record CreateOrderCommand(
    string CustomerFirstName,
    string CustomerLastName,
    string? CustomerPhone,
    string? CustomerEmail,
    DateTime EstimatedPickupTime,
    IReadOnlyList<CreateOrderItemDto> Items) : IRequest<CreateOrderResult>;

public record CreateOrderItemDto(int ProductId, int Quantity);

public record CreateOrderResult(
    int OrderId,
    DateOnly OrderDate,
    int DailyOrderNumber,
    decimal TotalAmount,
    // The handle the customer needs to reach their confirmation again.
    // Returned here so the frontend can navigate to a URL that survives a
    // refresh, instead of carrying the result in router state.
    // (GC-007 · C10)
    string PublicToken);
