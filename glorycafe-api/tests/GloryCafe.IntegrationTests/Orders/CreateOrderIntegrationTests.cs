using GloryCafe.Application.Orders.Commands.CreateOrder;
using GloryCafe.Domain.Entities;
using GloryCafe.Domain.Enums;
using GloryCafe.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.IntegrationTests.Orders;

/// <summary>
/// Happy-path coverage for the complete CreateOrder workflow: MediatR
/// pipeline, EF Core, transaction, advisory-lock allocator and real
/// PostgreSQL. Rejection, rollback and concurrency scenarios are deferred.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public class CreateOrderIntegrationTests : IntegrationTestBase
{
    private static readonly DateTime SeedTimestamp = new(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);

    public CreateOrderIntegrationTests(PostgresTestDatabase database) : base(database)
    {
    }

    [Fact]
    public async Task CreateOrder_PersistsOrderWithItems()
    {
        var (flatWhite, croissant) = await SeedCatalogAsync();

        var result = await SendAsync(NewCommand((flatWhite.Id, 2), (croissant.Id, 1)));

        var order = await QueryAsync(db => db.Orders
            .Include(o => o.Items)
            .SingleAsync(o => o.Id == result.OrderId));

        Assert.Equal(2, order.Items.Count);
        Assert.Equal(OrderStatus.Pending, order.Status);
        Assert.Equal("Ada", order.CustomerFirstName);
        Assert.Equal("ada@example.com", order.CustomerEmail);
    }

    [Fact]
    public async Task CreateOrder_PersistsPricesTakenFromTheProductTable()
    {
        var (flatWhite, croissant) = await SeedCatalogAsync();

        // 5.50 x 2 + 6.25 x 1 = 17.25
        var result = await SendAsync(NewCommand((flatWhite.Id, 2), (croissant.Id, 1)));

        var order = await QueryAsync(db => db.Orders
            .Include(o => o.Items)
            .SingleAsync(o => o.Id == result.OrderId));

        var coffeeLine = order.Items.Single(i => i.ProductId == flatWhite.Id);
        var pastryLine = order.Items.Single(i => i.ProductId == croissant.Id);

        Assert.Equal(5.50m, coffeeLine.UnitPrice);
        Assert.Equal(2, coffeeLine.Quantity);
        Assert.Equal(6.25m, pastryLine.UnitPrice);
        Assert.Equal(1, pastryLine.Quantity);

        var expectedTotal = order.Items.Sum(i => i.UnitPrice * i.Quantity);
        Assert.Equal(17.25m, expectedTotal);
        Assert.Equal(17.25m, order.TotalAmount);
        Assert.Equal(17.25m, result.TotalAmount);
    }

    [Fact]
    public async Task CreateOrder_PersistsSnapshotsThatSurviveLaterProductChanges()
    {
        var (flatWhite, _) = await SeedCatalogAsync();

        var result = await SendAsync(NewCommand((flatWhite.Id, 1)));

        // The cafe renames and reprices the product after the order was placed.
        await WriteAsync(async db =>
        {
            var product = await db.Products.SingleAsync(p => p.Id == flatWhite.Id);
            product.Name = "Flat White (large)";
            product.Price = 7.00m;
        });

        var item = await QueryAsync(db => db.OrderItems
            .SingleAsync(i => i.OrderId == result.OrderId));

        Assert.Equal("Flat White", item.ProductNameSnapshot);
        Assert.Equal(5.50m, item.UnitPrice);
    }

    [Fact]
    public async Task CreateOrder_ConsolidatesDuplicateProductIdsBeforePersistence()
    {
        var (flatWhite, _) = await SeedCatalogAsync();

        var result = await SendAsync(NewCommand((flatWhite.Id, 2), (flatWhite.Id, 3)));

        var items = await QueryAsync(db => db.OrderItems
            .Where(i => i.OrderId == result.OrderId)
            .ToListAsync());

        var item = Assert.Single(items);
        Assert.Equal(5, item.Quantity);
        Assert.Equal(27.50m, result.TotalAmount);
    }

    [Fact]
    public async Task CreateOrder_AssignsSequentialDailyOrderNumbers()
    {
        var (flatWhite, _) = await SeedCatalogAsync();

        var first = await SendAsync(NewCommand((flatWhite.Id, 1)));
        var second = await SendAsync(NewCommand((flatWhite.Id, 1)));

        Assert.Equal(1, first.DailyOrderNumber);
        Assert.Equal(2, second.DailyOrderNumber);

        var orders = await QueryAsync(db => db.Orders
            .OrderBy(o => o.Id)
            .ToListAsync());

        Assert.Equal(new[] { 1, 2 }, orders.Select(o => o.DailyOrderNumber).ToArray());
        Assert.All(orders, order => Assert.Equal(Clock.TodayInBusinessTimeZone, order.OrderDate));
    }

    [Fact]
    public async Task CreateOrder_NotifiesAndEmailsAfterTheOrderIsPersisted()
    {
        var (flatWhite, _) = await SeedCatalogAsync();

        var result = await SendAsync(NewCommand((flatWhite.Id, 2)));

        var notification = Assert.Single(Notifications.Sent);
        Assert.Equal(result.OrderId, notification.Id);
        Assert.Equal(result.DailyOrderNumber, notification.DailyOrderNumber);
        Assert.Equal(result.TotalAmount, notification.TotalAmount);
        Assert.Equal(1, notification.ItemCount);

        var email = Assert.Single(EmailSender.Sent);
        Assert.Equal("ada@example.com", email.To);
        Assert.Contains($"#{result.DailyOrderNumber}", email.Subject);

        // Both side effects describe an order that really reached PostgreSQL.
        var persisted = await QueryAsync(db => db.Orders.AnyAsync(o => o.Id == result.OrderId));
        Assert.True(persisted);
    }

    private async Task<(Product FlatWhite, Product Croissant)> SeedCatalogAsync()
    {
        var category = new Category
        {
            Name = "Coffee",
            DisplayOrder = 1,
            CreatedAt = SeedTimestamp,
        };

        var flatWhite = new Product
        {
            Name = "Flat White",
            Description = "Smooth espresso with velvety steamed milk.",
            Price = 5.50m,
            IsAvailable = true,
            Category = category,
            CreatedAt = SeedTimestamp,
        };

        var croissant = new Product
        {
            Name = "Croissant",
            Description = "Buttery, flaky French-style pastry baked daily.",
            Price = 6.25m,
            IsAvailable = true,
            Category = category,
            CreatedAt = SeedTimestamp,
        };

        await WriteAsync(db =>
        {
            db.Categories.Add(category);
            db.Products.AddRange(flatWhite, croissant);
            return Task.CompletedTask;
        });

        return (flatWhite, croissant);
    }

    private CreateOrderCommand NewCommand(params (int ProductId, int Quantity)[] items) =>
        new(
            CustomerFirstName: "Ada",
            CustomerLastName: "Lovelace",
            CustomerPhone: null,
            CustomerEmail: "ada@example.com",
            // Relative to the injected clock, which the validator now reads
            // too. This used to have to come from DateTime.UtcNow because
            // the validator ignored IClock — the workaround that GC-007 · C6
            // removed. FakeClock sits on a Thursday morning inside trading
            // hours, so these tests no longer depend on the day they run.
            EstimatedPickupTime: Clock.UtcNow.AddMinutes(30),
            Items: items
                .Select(item => new CreateOrderItemDto(item.ProductId, item.Quantity))
                .ToList());
}
