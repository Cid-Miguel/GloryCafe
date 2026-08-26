using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GloryCafe.API.Hubs;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Domain.Enums;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Orders;

/// <summary>
/// The customer's real-time channel, exercised through a real SignalR
/// client against the real hub — not by constructing the hub class with a
/// mocked caller context, which would mostly assert that the mock works.
///
/// The two properties worth the setup cost are that a customer receives
/// their own order's progress, and that they receive nothing else.
/// (GC-007 · C9)
/// </summary>
public class OrderStatusHubTests : ApiTestBase
{
    private static readonly TimeSpan EventTimeout = TimeSpan.FromSeconds(10);

    public OrderStatusHubTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Subscribing_with_a_real_token_returns_the_current_status()
    {
        using var client = CreateClient();
        var order = await PlaceOrderAsync(client);

        await using var connection = BuildConnection();
        await connection.StartAsync();

        var snapshot = await connection.InvokeAsync<OrderStatusSnapshot?>(
            "Subscribe", order.PublicToken);

        Assert.NotNull(snapshot);
        Assert.Equal(OrderStatus.Pending, snapshot!.Status);
    }

    /// <summary>
    /// The snapshot exists to close a race: an order that becomes Ready
    /// between the page's HTTP read and this subscription would otherwise
    /// leave the customer on a stale word with no event coming to fix it.
    /// </summary>
    [Fact]
    public async Task The_snapshot_reflects_a_change_that_happened_before_subscribing()
    {
        using var client = CreateClient();
        var order = await PlaceOrderAsync(client);

        using var admin = await CreateAdminClientAsync();
        await AdvanceAsync(admin, order.OrderId, OrderStatus.Preparing);

        await using var connection = BuildConnection();
        await connection.StartAsync();

        var snapshot = await connection.InvokeAsync<OrderStatusSnapshot?>(
            "Subscribe", order.PublicToken);

        Assert.Equal(OrderStatus.Preparing, snapshot!.Status);
    }

    [Fact]
    public async Task Subscribing_with_an_unknown_token_returns_nothing()
    {
        await using var connection = BuildConnection();
        await connection.StartAsync();

        var snapshot = await connection.InvokeAsync<OrderStatusSnapshot?>(
            "Subscribe", Guid.NewGuid().ToString("N"));

        Assert.Null(snapshot);
    }

    [Fact]
    public async Task The_hub_needs_no_authentication()
    {
        // No token, no header, nothing. The order's token is the whole of
        // the authorisation, exactly as on GET /api/orders/{token}.
        await using var connection = BuildConnection();

        await connection.StartAsync();

        Assert.Equal(HubConnectionState.Connected, connection.State);
    }

    [Fact]
    public async Task A_status_change_reaches_the_customer_holding_that_token()
    {
        using var client = CreateClient();
        var order = await PlaceOrderAsync(client);

        await using var connection = BuildConnection();

        var received = new TaskCompletionSource<OrderStatus>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<StatusChanged>(
            OrderStatusHub.StatusChangedEvent,
            payload => received.TrySetResult(payload.Status));

        await connection.StartAsync();
        await connection.InvokeAsync<OrderStatusSnapshot?>("Subscribe", order.PublicToken);

        using var admin = await CreateAdminClientAsync();
        await AdvanceAsync(admin, order.OrderId, OrderStatus.Preparing);

        Assert.Equal(OrderStatus.Preparing, await WithTimeoutAsync(received.Task));
    }

    /// <summary>
    /// The isolation guarantee. Publishing to Clients.All instead of the
    /// group would push every order's progress to everyone watching any
    /// order — and this is the test that would catch it.
    /// </summary>
    [Fact]
    public async Task A_status_change_does_not_reach_someone_holding_a_different_token()
    {
        using var client = CreateClient();
        var mine = await PlaceOrderAsync(client);
        var theirs = await PlaceOrderAsync(client);

        await using var connection = BuildConnection();

        // ONE handler, registered before anything is published, collecting
        // everything. Registering a second one later would start counting
        // after the events had already been delivered, and the assertion
        // would then be measuring its own lateness.
        var everything = new List<OrderStatus>();
        var sawSomething = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<StatusChanged>(OrderStatusHub.StatusChangedEvent, payload =>
        {
            lock (everything) { everything.Add(payload.Status); }
            sawSomething.TrySetResult(true);
        });

        await connection.StartAsync();
        await connection.InvokeAsync<OrderStatusSnapshot?>("Subscribe", mine.PublicToken);

        using var admin = await CreateAdminClientAsync();

        // Theirs FIRST. If this leaked, it is already queued ahead of mine
        // on the same connection, so the count below catches it.
        await AdvanceAsync(admin, theirs.OrderId, OrderStatus.Preparing);

        // Then mine, so the wait ends on a real event rather than on a
        // timeout — a test that only ever waits for nothing passes just as
        // well when the whole hub is broken.
        await AdvanceAsync(admin, mine.OrderId, OrderStatus.Preparing);

        await WithTimeoutAsync(sawSomething.Task);

        // Let anything still in flight land before counting.
        await Task.Delay(TimeSpan.FromMilliseconds(500));

        lock (everything)
        {
            Assert.Single(everything);
            Assert.Equal(OrderStatus.Preparing, everything[0]);
        }
    }

    /// <summary>
    /// The browser has no JsonStringEnumConverter — it gets whatever the
    /// server serialises. SignalR's protocol options are a separate tree
    /// from AddControllers', so without configuring both, the REST API
    /// says "Preparing" and the hub says 2 for the same value.
    /// </summary>
    [Fact]
    public async Task The_status_arrives_as_a_word_not_a_number()
    {
        using var client = CreateClient();
        var order = await PlaceOrderAsync(client);

        await using var connection = BuildConnection();

        var received = new TaskCompletionSource<JsonElement>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        connection.On<JsonElement>(
            OrderStatusHub.StatusChangedEvent,
            payload => received.TrySetResult(payload));

        await connection.StartAsync();
        await connection.InvokeAsync<OrderStatusSnapshot?>("Subscribe", order.PublicToken);

        using var admin = await CreateAdminClientAsync();
        await AdvanceAsync(admin, order.OrderId, OrderStatus.Preparing);

        var raw = await WithTimeoutAsync(received.Task);
        var status = raw.GetProperty("status");

        Assert.Equal(JsonValueKind.String, status.ValueKind);
        Assert.Equal("Preparing", status.GetString());
    }

    /// <summary>
    /// The rate limiter does not see hub invocations — it runs on HTTP
    /// requests, and a socket is opened once. Without the per-connection
    /// cap this method is a token oracle at wire speed.
    ///
    /// Raising MaxSubscribeAttemptsPerConnection to int.MaxValue turns
    /// this red, which is the point.
    /// </summary>
    [Fact]
    public async Task Hammering_subscribe_with_bad_tokens_closes_the_connection()
    {
        await using var connection = BuildConnection();

        var closed = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += _ =>
        {
            closed.TrySetResult(true);
            return Task.CompletedTask;
        };

        await connection.StartAsync();

        // Well beyond the allowance; the connection must not survive it.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                await connection.InvokeAsync<OrderStatusSnapshot?>(
                    "Subscribe", Guid.NewGuid().ToString("N"));
            }
            catch
            {
                // Expected once the server drops the connection.
                break;
            }
        }

        await WithTimeoutAsync(closed.Task);
        Assert.Equal(HubConnectionState.Disconnected, connection.State);
    }

    /// <summary>
    /// The group is addressed by the token's hash, so a leaked group name
    /// is not a leaked capability. Asserted because it is the kind of
    /// indirection a later refactor "simplifies" away.
    /// </summary>
    [Fact]
    public void The_group_name_is_not_the_token()
    {
        const string token = "a-public-token-value";

        var group = OrderStatusHub.GroupFor(token);

        Assert.DoesNotContain(token, group);
        Assert.Equal(64, group.Length);
        Assert.Equal(group, OrderStatusHub.GroupFor(token));
        Assert.NotEqual(group, OrderStatusHub.GroupFor(token + "x"));
    }

    private HubConnection BuildConnection() =>
        new HubConnectionBuilder()
            .WithUrl(
                new Uri(Fixture.Factory.Server.BaseAddress, OrderStatusHub.Path.TrimStart('/')),
                options =>
                {
                    options.HttpMessageHandlerFactory = _ => Fixture.Factory.Server.CreateHandler();
                    // TestServer speaks HTTP, not WebSockets, without extra
                    // plumbing; long polling exercises the same hub.
                    options.Transports = HttpTransportType.LongPolling;
                })
            .AddJsonProtocol(options =>
                // The .NET client needs this to read the strings the server
                // now sends. A browser needs nothing — it reads the JSON
                // as-is, which is what the serialisation test asserts.
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

    /// <summary>
    /// Waits for something the hub is supposed to cause, and says so
    /// plainly when it does not. A bare Assert.Same here reports "values
    /// are not the same instance", which tells whoever is reading the CI
    /// output nothing at all about what actually went wrong.
    /// </summary>
    private static async Task<T> WithTimeoutAsync<T>(
        Task<T> task,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(task))] string? what = null)
    {
        var completed = await Task.WhenAny(task, Task.Delay(EventTimeout));

        if (completed != task)
            Assert.Fail($"Timed out after {EventTimeout.TotalSeconds}s waiting for: {what}");

        return await task;
    }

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
                customerFirstName = "Hub",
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

    private record StatusChanged(OrderStatus Status, DateTime ChangedAt);
}
