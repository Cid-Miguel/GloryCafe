using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Domain.Entities;

namespace GloryCafe.Application.Orders.Commands.CreateOrder;

public record PricedOrderLine(
    int ProductId,
    string ProductNameSnapshot,
    decimal UnitPrice,
    int Quantity)
{
    public decimal LineTotal => UnitPrice * Quantity;
}

public record PricedOrder(IReadOnlyList<PricedOrderLine> Lines, decimal Total);

/// <summary>
/// Prices an order from trusted server-side product data. Requests carry
/// product ids and quantities only — never prices — so this is the single
/// place that decides what a customer is charged.
/// </summary>
public static class OrderPricing
{
    public static PricedOrder Calculate(
        IReadOnlyList<CreateOrderItemDto> requestedItems,
        IReadOnlyDictionary<int, Product> products)
    {
        EnsureAllProductsExist(requestedItems, products);
        EnsureRequestedProductsAvailable(requestedItems, products);

        var lines = requestedItems
            .GroupBy(i => i.ProductId)
            .Select(group =>
            {
                var product = products[group.Key];
                return new PricedOrderLine(
                    product.Id,
                    product.Name,
                    product.Price,
                    group.Sum(i => i.Quantity));
            })
            .ToList();

        return new PricedOrder(lines, lines.Sum(line => line.LineTotal));
    }

    private static void EnsureAllProductsExist(
        IReadOnlyList<CreateOrderItemDto> requestedItems,
        IReadOnlyDictionary<int, Product> products)
    {
        var missing = requestedItems
            .Select(i => i.ProductId)
            .Distinct()
            .Where(id => !products.ContainsKey(id))
            .ToList();

        if (missing.Count > 0)
        {
            throw new NotFoundException(nameof(Product), string.Join(",", missing));
        }
    }

    private static void EnsureRequestedProductsAvailable(
        IReadOnlyList<CreateOrderItemDto> requestedItems,
        IReadOnlyDictionary<int, Product> products)
    {
        var requestedIds = requestedItems.Select(i => i.ProductId).ToHashSet();

        var unavailable = products.Values
            .Where(p => requestedIds.Contains(p.Id) && !p.IsAvailable)
            .Select(p => p.Name)
            .ToList();

        if (unavailable.Count > 0)
        {
            var errors = new Dictionary<string, string[]>
            {
                ["Items"] = unavailable.Select(name => $"Product '{name}' is not available.").ToArray(),
            };
            throw new ValidationException(errors);
        }
    }
}
