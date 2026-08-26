using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Enums;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Orders;

/// <summary>
/// C9: the customer had no way of learning their order was ready. They
/// placed it and then stood there, which makes "skip the queue" a promise
/// the product could not keep.
///
/// These cover what the barista's tap must cause — and, just as much,
/// what it must not: a failing push cannot turn a committed transition
/// into an error, because the retry that invites is a 409 on the busiest
/// device in the building.
/// </summary>
public class OrderStatusNotificationTests : ApiTestBase
{
    public OrderStatusNotificationTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Advancing_an_order_notifies_the_token_that_owns_it()
    {
        var notifications = new RecordingOrderNotificationService();
        using var factory = FactoryWith(notifications);
        using var client = factory.CreateClient();

        var order = await PlaceOrderAsync(client);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        await AdvanceAsync(admin, order.OrderId, OrderStatus.Preparing);

        var push = Assert.Single(notifications.StatusPushes);
        Assert.Equal(order.PublicToken, push.Token);
        Assert.Equal(OrderStatus.Preparing, push.Notification.Status);
    }

    /// <summary>
    /// Every step of the lifecycle, not just the first. Preparing is the
    /// one a test would naturally check; Ready is the one the customer is
    /// actually waiting for.
    /// </summary>
    [Fact]
    public async Task Every_step_of_the_lifecycle_reaches_the_customer()
    {
        var notifications = new RecordingOrderNotificationService();
        using var factory = FactoryWith(notifications);
        using var client = factory.CreateClient();

        var order = await PlaceOrderAsync(client);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        await AdvanceAsync(admin, order.OrderId, OrderStatus.Preparing);
        await AdvanceAsync(admin, order.OrderId, OrderStatus.Ready);
        await AdvanceAsync(admin, order.OrderId, OrderStatus.Completed);

        Assert.Equal(
            new[] { OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Completed },
            notifications.StatusPushes.Select(p => p.Notification.Status));

        Assert.All(
            notifications.StatusPushes,
            p => Assert.Equal(order.PublicToken, p.Token));
    }

    /// <summary>
    /// The mirror of C1 on the update path. The transition is committed
    /// before the push is attempted, so a dead hub must leave the barista
    /// with a successful tap and the order genuinely moved.
    ///
    /// Removing the try/catch in the handler turns this red.
    /// </summary>
    [Fact]
    public async Task A_failing_push_still_leaves_the_order_moved_and_the_request_successful()
    {
        var notifications = new RecordingOrderNotificationService
        {
            ThrowOnSend = new InvalidOperationException("SignalR is down."),
        };

        using var factory = FactoryWith(notifications);
        using var client = factory.CreateClient();

        var order = await PlaceOrderAsync(client);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        var response = await admin.PatchAsJsonAsync(
            $"/api/admin/orders/{order.OrderId}/status",
            new { status = OrderStatus.Preparing },
            Json);

        await AssertStatusAsync(HttpStatusCode.NoContent, response);

        var persisted = await QueryAsync(db => db.Orders
            .Where(o => o.Id == order.OrderId)
            .Select(o => o.Status)
            .SingleAsync());

        Assert.Equal(OrderStatus.Preparing, persisted);
    }

    /// <summary>
    /// A rejected transition changed nothing, so telling the customer
    /// anything would be telling them something false.
    /// </summary>
    [Fact]
    public async Task An_illegal_transition_notifies_nobody()
    {
        var notifications = new RecordingOrderNotificationService();
        using var factory = FactoryWith(notifications);
        using var client = factory.CreateClient();

        var order = await PlaceOrderAsync(client);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        // Pending -> Ready skips Preparing; the entity refuses it.
        var response = await admin.PatchAsJsonAsync(
            $"/api/admin/orders/{order.OrderId}/status",
            new { status = OrderStatus.Ready },
            Json);

        await AssertStatusAsync(HttpStatusCode.Conflict, response);
        Assert.Empty(notifications.StatusPushes);
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> FactoryWith(
        RecordingOrderNotificationService notifications) =>
        Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                // Singleton, not scoped: the assertion runs on the test's
                // thread after the request that recorded it has ended.
                services.AddSingleton<IOrderNotificationService>(notifications)));

    private async Task AdvanceAsync(HttpClient admin, int orderId, OrderStatus status)
    {
        var response = await admin.PatchAsJsonAsync(
            $"/api/admin/orders/{orderId}/status",
            new { status },
            Json);

        await AssertStatusAsync(HttpStatusCode.NoContent, response);
    }

    private async Task<CreatedOrder> PlaceOrderAsync(HttpClient client)
    {
        var productId = await QueryAsync(db => db.Products
            .Where(p => p.IsAvailable)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .FirstAsync());

        var response = await client.PostAsJsonAsync(
            "/api/orders",
            new
            {
                customerFirstName = "Status",
                customerLastName = "Watcher",
                customerPhone = "+61 400 000 000",
                customerEmail = (string?)null,
                estimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
                items = new[] { new { productId, quantity = 1 } },
            },
            Json);

        await AssertStatusAsync(HttpStatusCode.Created, response);
        return (await response.Content.ReadFromJsonAsync<CreatedOrder>(Json))!;
    }

    private record CreatedOrder(int OrderId, string PublicToken);
}
