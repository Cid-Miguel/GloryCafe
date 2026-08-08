using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GloryCafe.ApiTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.ApiTests.Orders;

/// <summary>
/// C10: the daily order number IS the product, and before this it lived
/// only in router state — one refresh and the customer had nothing. The
/// token makes the confirmation a real, fetchable URL.
/// </summary>
public class PublicOrderLookupTests : ApiTestBase
{
    public PublicOrderLookupTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task An_order_can_be_fetched_again_with_the_token_it_returned()
    {
        using var client = CreateClient();

        var created = await PlaceOrderAsync(client);

        var response = await client.GetAsync($"/api/orders/{created.PublicToken}");
        await AssertStatusAsync(HttpStatusCode.OK, response);

        var fetched = (await response.Content.ReadFromJsonAsync<PublicOrder>(Json))!;

        // The two things the customer actually needs after a refresh.
        Assert.Equal(created.DailyOrderNumber, fetched.DailyOrderNumber);
        Assert.Equal(created.TotalAmount, fetched.TotalAmount);
        Assert.NotEmpty(fetched.Items);
    }

    /// <summary>
    /// The token travels in a URL — browser history, pasted links, proxy
    /// logs — so everything it reaches must be safe to leak. Asserts on
    /// the RAW JSON as well as the property names: a field added to the
    /// response later would slip past a typed assertion unnoticed.
    ///
    /// The guarantee is unqualified — no personal data at all. The first
    /// name was dropped in review rather than defend an exception.
    /// </summary>
    [Fact]
    public async Task The_public_response_carries_no_personal_data()
    {
        using var client = CreateClient();

        var created = await PlaceOrderAsync(
            client,
            phone: "+61 400 555 111",
            email: "private.customer@example.com");

        var response = await client.GetAsync($"/api/orders/{created.PublicToken}");
        var raw = await response.Content.ReadAsStringAsync();

        Assert.DoesNotContain("private.customer@example.com", raw);
        Assert.DoesNotContain("400 555 111", raw);
        Assert.DoesNotContain("Lovelace", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ada", raw, StringComparison.OrdinalIgnoreCase);

        // Enumerated explicitly so adding any customer field to the DTO
        // fails here instead of shipping quietly.
        using var document = JsonDocument.Parse(raw);
        var properties = document.RootElement.EnumerateObject()
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.DoesNotContain(properties, p => p.StartsWith("customer", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task An_unknown_token_is_not_found()
    {
        using var client = CreateClient();

        var response = await client.GetAsync($"/api/orders/{Guid.NewGuid():N}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Lookup_requires_no_authentication()
    {
        using var client = CreateClient();
        var created = await PlaceOrderAsync(client);

        // A brand-new client with no Authorization header at all.
        using var anonymous = CreateClient();
        var response = await anonymous.GetAsync($"/api/orders/{created.PublicToken}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Every_order_gets_a_distinct_token()
    {
        using var client = CreateClient();

        var first = await PlaceOrderAsync(client);
        var second = await PlaceOrderAsync(client);

        Assert.NotEqual(first.PublicToken, second.PublicToken);
        Assert.True(first.PublicToken.Length >= 20, "Token is too short to resist guessing.");
    }

    /// <summary>
    /// Location must name something fetchable. It previously pointed at
    /// the POST action itself, so an order could not be looked up at all.
    /// </summary>
    [Fact]
    public async Task Created_response_points_Location_at_the_lookup_endpoint()
    {
        using var client = CreateClient();

        var response = await PostOrderAsync(client);
        var created = (await response.Content.ReadFromJsonAsync<CreatedOrder>(Json))!;

        var location = response.Headers.Location!.ToString();

        // Case-insensitive: ASP.NET builds the path from the controller
        // name ("/api/Orders/..."), and route matching ignores case.
        Assert.Contains(
            $"/api/orders/{created.PublicToken}",
            location,
            StringComparison.OrdinalIgnoreCase);

        // The assertion that actually matters — the URL resolves.
        var followed = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, followed.StatusCode);
    }

    private async Task<CreatedOrder> PlaceOrderAsync(
        HttpClient client,
        string? phone = "+61 400 000 000",
        string? email = null)
    {
        var response = await PostOrderAsync(client, phone, email);
        await AssertStatusAsync(HttpStatusCode.Created, response);
        return (await response.Content.ReadFromJsonAsync<CreatedOrder>(Json))!;
    }

    private async Task<HttpResponseMessage> PostOrderAsync(
        HttpClient client,
        string? phone = "+61 400 000 000",
        string? email = null)
    {
        var productId = await QueryAsync(db => db.Products
            .Where(p => p.IsAvailable)
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .FirstAsync());

        return await client.PostAsJsonAsync(
            "/api/orders",
            new
            {
                customerFirstName = "Ada",
                customerLastName = "Lovelace",
                customerPhone = phone,
                customerEmail = email,
                estimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
                items = new[] { new { productId, quantity = 1 } },
            },
            Json);
    }

    private record CreatedOrder(
        int OrderId,
        int DailyOrderNumber,
        decimal TotalAmount,
        string PublicToken);

    private record PublicOrder(
        string PublicToken,
        int DailyOrderNumber,
        decimal TotalAmount,
        IReadOnlyList<PublicOrderItem> Items);

    private record PublicOrderItem(string ProductNameSnapshot, decimal UnitPrice, int Quantity);
}
