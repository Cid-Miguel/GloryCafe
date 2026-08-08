using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Notifications;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Orders;

/// <summary>
/// C1: the order is committed before the real-time push and the
/// confirmation email are attempted. Neither may turn a placed order
/// into an error response — that would invite a retry and a duplicate.
/// </summary>
public class CreateOrderResilienceTests : ApiTestBase
{
    public CreateOrderResilienceTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Order_is_created_even_when_the_realtime_notification_throws()
    {
        using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<IOrderNotificationService, ThrowingNotificationService>()));

        using var client = factory.CreateClient();

        var productId = await QueryAsync(db => db.Products
            .Where(p => p.IsAvailable)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .FirstAsync());

        var response = await client.PostAsJsonAsync(
            "/api/orders",
            new
            {
                customerFirstName = "Resilience",
                customerLastName = "Test",
                customerPhone = "+61 400 111 222",
                customerEmail = (string?)null,
                estimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
                items = new[] { new { productId, quantity = 1 } },
            },
            Json);

        await AssertStatusAsync(HttpStatusCode.Created, response);

        var created = (await response.Content.ReadFromJsonAsync<CreatedOrder>(Json))!;

        var persisted = await QueryAsync(db =>
            db.Orders.AnyAsync(o => o.Id == created.OrderId));

        Assert.True(persisted, "The order must survive a failing notification.");
    }

    private sealed class ThrowingNotificationService : IOrderNotificationService
    {
        public Task NotifyOrderCreatedAsync(
            OrderCreatedNotification notification,
            CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("SignalR is down.");
    }

    private record CreatedOrder(int OrderId, int DailyOrderNumber, decimal TotalAmount);
}
