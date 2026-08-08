using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.ApiTests.Orders;

/// <summary>
/// C1: a network-level retry of POST /api/orders must not create a
/// second order. Without the header nothing changes, so the endpoint
/// stays backward-compatible while the frontend catches up in 1B.
/// </summary>
public class CreateOrderIdempotencyTests : ApiTestBase
{
    public CreateOrderIdempotencyTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Same_key_twice_creates_one_order_and_replays_the_response()
    {
        using var client = CreateClient();
        var payload = await BuildOrderPayloadAsync(quantity: 2);
        var key = Guid.NewGuid().ToString("N");

        var first = await PostOrderAsync(client, payload, key);
        var second = await PostOrderAsync(client, payload, key);

        await AssertStatusAsync(HttpStatusCode.Created, first);
        await AssertStatusAsync(HttpStatusCode.Created, second);

        var firstBody = (await first.Content.ReadFromJsonAsync<CreateOrderResponse>(Json))!;
        var secondBody = (await second.Content.ReadFromJsonAsync<CreateOrderResponse>(Json))!;

        // The replay is the original response, byte for byte in meaning.
        Assert.Equal(firstBody.OrderId, secondBody.OrderId);
        Assert.Equal(firstBody.DailyOrderNumber, secondBody.DailyOrderNumber);
        Assert.Equal(firstBody.TotalAmount, secondBody.TotalAmount);

        var ordersWithThatId = await QueryAsync(db =>
            db.Orders.CountAsync(o => o.Id == firstBody.OrderId));
        Assert.Equal(1, ordersWithThatId);
    }

    [Fact]
    public async Task Different_keys_create_separate_orders()
    {
        using var client = CreateClient();
        var payload = await BuildOrderPayloadAsync(quantity: 1);

        var first = await PostOrderAsync(client, payload, Guid.NewGuid().ToString("N"));
        var second = await PostOrderAsync(client, payload, Guid.NewGuid().ToString("N"));

        var firstBody = (await first.Content.ReadFromJsonAsync<CreateOrderResponse>(Json))!;
        var secondBody = (await second.Content.ReadFromJsonAsync<CreateOrderResponse>(Json))!;

        Assert.NotEqual(firstBody.OrderId, secondBody.OrderId);
    }

    [Fact]
    public async Task Reusing_a_key_with_a_different_payload_is_a_conflict()
    {
        using var client = CreateClient();
        var key = Guid.NewGuid().ToString("N");

        await PostOrderAsync(client, await BuildOrderPayloadAsync(quantity: 1), key);
        var reused = await PostOrderAsync(client, await BuildOrderPayloadAsync(quantity: 5), key);

        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);
    }

    [Fact]
    public async Task Without_the_header_each_request_creates_an_order()
    {
        using var client = CreateClient();
        var payload = await BuildOrderPayloadAsync(quantity: 1);

        var first = await PostOrderAsync(client, payload, idempotencyKey: null);
        var second = await PostOrderAsync(client, payload, idempotencyKey: null);

        var firstBody = (await first.Content.ReadFromJsonAsync<CreateOrderResponse>(Json))!;
        var secondBody = (await second.Content.ReadFromJsonAsync<CreateOrderResponse>(Json))!;

        Assert.NotEqual(firstBody.OrderId, secondBody.OrderId);
    }

    /// <summary>
    /// A rejected request must not burn the key — otherwise a client that
    /// fixes its payload and retries would be stuck on a 409 forever.
    /// </summary>
    [Fact]
    public async Task A_failed_request_releases_the_key()
    {
        using var client = CreateClient();
        var key = Guid.NewGuid().ToString("N");

        var invalid = await PostOrderAsync(
            client,
            new
            {
                customerFirstName = "",
                customerLastName = "",
                customerPhone = (string?)null,
                customerEmail = (string?)null,
                estimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
                items = Array.Empty<object>(),
            },
            key);

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var reserved = await QueryAsync(db =>
            db.IdempotencyRecords.AnyAsync(r => r.Key == key));
        Assert.False(reserved);

        // The same key now works for a well-formed request.
        var retry = await PostOrderAsync(client, await BuildOrderPayloadAsync(quantity: 1), key);
        Assert.Equal(HttpStatusCode.Created, retry.StatusCode);
    }

    /// <summary>
    /// The state left behind when the order was created but storing its
    /// response failed (see IdempotencyKeyFilterAttribute.TryCompleteAsync).
    /// A retry must be refused, never served by creating a second order —
    /// this is the invariant the whole filter exists for.
    /// </summary>
    [Fact]
    public async Task An_incomplete_reservation_conflicts_instead_of_creating_a_second_order()
    {
        using var client = CreateClient();
        var key = Guid.NewGuid().ToString("N");
        var payload = await BuildOrderPayloadAsync(quantity: 1);

        // Place a real order so the stored RequestHash is correct BY
        // CONSTRUCTION. Fabricating a hash here would send the retry down
        // the payload-mismatch branch instead, and this test would pass
        // while covering nothing.
        var original = await PostOrderAsync(client, payload, key);
        await AssertStatusAsync(HttpStatusCode.Created, original);

        // Now reproduce the state TryCompleteAsync leaves behind when
        // storing the response fails: reservation present, response never
        // recorded.
        await WriteAsync(async db =>
            await db.IdempotencyRecords
                .Where(r => r.Key == key)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.ResponseStatusCode, (int?)null)
                    .SetProperty(r => r.ResponseBody, (string?)null)
                    .SetProperty(r => r.CompletedAt, (DateTime?)null)));

        var ordersBefore = await QueryAsync(db => db.Orders.CountAsync());

        var retry = await PostOrderAsync(client, payload, key);

        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);

        // Pins the branch: without this the test would still pass if the
        // filter started rejecting for the wrong reason.
        var problem = await retry.Content.ReadFromJsonAsync<ProblemResponse>(Json);
        Assert.Equal("Request in progress", problem!.Title);

        var ordersAfter = await QueryAsync(db => db.Orders.CountAsync());
        Assert.Equal(ordersBefore, ordersAfter);
    }

    private record ProblemResponse(string Title, int Status);

    private static Task<HttpResponseMessage> PostOrderAsync(
        HttpClient client,
        object payload,
        string? idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = JsonContent.Create(payload, options: Json),
        };

        if (idempotencyKey is not null)
            request.Headers.Add("Idempotency-Key", idempotencyKey);

        return client.SendAsync(request);
    }

    /// <summary>
    /// Uses whatever the production seeder created, so the payload is
    /// always valid against the live catalogue.
    /// </summary>
    private async Task<object> BuildOrderPayloadAsync(int quantity)
    {
        var productId = await QueryAsync(db => db.Products
            .Where(p => p.IsAvailable)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .FirstAsync());

        return new
        {
            customerFirstName = "Idempotency",
            customerLastName = "Test",
            customerPhone = "+61 400 000 000",
            customerEmail = (string?)null,
            estimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
            items = new[] { new { productId, quantity } },
        };
    }

    private record CreateOrderResponse(
        int OrderId,
        string OrderDate,
        int DailyOrderNumber,
        decimal TotalAmount);
}
