using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Orders.Commands.CreateOrder;
using GloryCafe.Domain.Entities;

namespace GloryCafe.Tests.Application.Orders;

public class OrderPricingTests
{
    private static Product Product(int id, string name, decimal price, bool isAvailable = true)
        => new() { Id = id, Name = name, Price = price, IsAvailable = isAvailable };

    private static IReadOnlyDictionary<int, Product> Catalog(params Product[] products)
        => products.ToDictionary(p => p.Id);

    [Fact]
    public void Calculate_TakesUnitPriceFromServerProduct()
    {
        var products = Catalog(Product(1, "Flat White", 5.50m));
        var items = new[] { new CreateOrderItemDto(1, 1) };

        var result = OrderPricing.Calculate(items, products);

        Assert.Equal(5.50m, Assert.Single(result.Lines).UnitPrice);
        Assert.Equal(5.50m, result.Total);
    }

    [Fact]
    public void Calculate_SnapshotsProductNameAndUnitPrice()
    {
        var product = Product(1, "Flat White", 5.50m);
        var items = new[] { new CreateOrderItemDto(1, 1) };

        var line = Assert.Single(OrderPricing.Calculate(items, Catalog(product)).Lines);

        Assert.Equal("Flat White", line.ProductNameSnapshot);
        Assert.Equal(5.50m, line.UnitPrice);

        product.Name = "Renamed Later";
        product.Price = 99.00m;

        Assert.Equal("Flat White", line.ProductNameSnapshot);
        Assert.Equal(5.50m, line.UnitPrice);
    }

    [Fact]
    public void Calculate_MultipliesUnitPriceByQuantity_ForLineTotal()
    {
        var products = Catalog(Product(1, "Flat White", 5.50m));
        var items = new[] { new CreateOrderItemDto(1, 3) };

        var result = OrderPricing.Calculate(items, products);

        var line = Assert.Single(result.Lines);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(16.50m, line.LineTotal);
        Assert.Equal(16.50m, result.Total);
    }

    [Fact]
    public void Calculate_SumsEveryLineTotal_ForOrderTotal()
    {
        var products = Catalog(
            Product(1, "Flat White", 5.50m),
            Product(2, "Croissant", 6.50m));
        var items = new[]
        {
            new CreateOrderItemDto(1, 2),
            new CreateOrderItemDto(2, 1),
        };

        var result = OrderPricing.Calculate(items, products);

        Assert.Equal(2, result.Lines.Count);
        Assert.Equal(17.50m, result.Total);
    }

    [Fact]
    public void Calculate_ConsolidatesDuplicateProductIds_IntoOneLine()
    {
        var products = Catalog(Product(1, "Flat White", 5.50m));
        var items = new[]
        {
            new CreateOrderItemDto(1, 2),
            new CreateOrderItemDto(1, 3),
        };

        var result = OrderPricing.Calculate(items, products);

        var line = Assert.Single(result.Lines);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(27.50m, result.Total);
    }

    [Fact]
    public void Calculate_KeepsExactDecimalPrecision_AcrossLines()
    {
        var products = Catalog(
            Product(1, "Long Black", 5.10m),
            Product(2, "Latte", 5.20m));
        var items = new[]
        {
            new CreateOrderItemDto(1, 1),
            new CreateOrderItemDto(2, 1),
        };

        var result = OrderPricing.Calculate(items, products);

        Assert.Equal(10.30m, result.Total);
    }

    [Fact]
    public void Calculate_Throws_WhenRequestedProductDoesNotExist()
    {
        var products = Catalog(Product(1, "Flat White", 5.50m));
        var items = new[]
        {
            new CreateOrderItemDto(1, 1),
            new CreateOrderItemDto(42, 1),
        };

        var exception = Assert.Throws<NotFoundException>(
            () => OrderPricing.Calculate(items, products));

        Assert.Contains("42", exception.Message);
    }

    [Fact]
    public void Calculate_IgnoresUnavailableProductsThatWereNotRequested()
    {
        var products = Catalog(
            Product(1, "Flat White", 5.50m),
            Product(2, "Sold Out Muffin", 4.00m, isAvailable: false));
        var items = new[] { new CreateOrderItemDto(1, 1) };

        var result = OrderPricing.Calculate(items, products);

        var line = Assert.Single(result.Lines);
        Assert.Equal(1, line.ProductId);
        Assert.Equal(5.50m, result.Total);
    }

    [Fact]
    public void Calculate_Throws_WhenRequestedProductIsUnavailable()
    {
        var products = Catalog(Product(1, "Flat White", 5.50m, isAvailable: false));
        var items = new[] { new CreateOrderItemDto(1, 1) };

        var exception = Assert.Throws<ValidationException>(
            () => OrderPricing.Calculate(items, products));

        Assert.Equal(
            new[] { "Product 'Flat White' is not available." },
            exception.Errors["Items"]);
    }
}
