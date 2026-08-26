using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Orders.Commands.CreateOrder;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.ApiTests.Shop;

/// <summary>
/// The barista's stop tap, over HTTP.
///
/// <b>These mutate state the whole collection shares.</b> Every test here
/// goes through <see cref="WhilePausedAsync"/>, which resumes in a finally
/// — a pause left behind would make every other order-placing test in the
/// suite fail, and the failures would point anywhere but here.
/// </summary>
public class OrderPauseTests : ApiTestBase
{
    public OrderPauseTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task A_paused_cafe_refuses_new_orders()
    {
        using var client = CreateClient();

        await WhilePausedAsync("Back in 20 minutes.", async () =>
        {
            var response = await PostOrderAsync(client);

            await AssertStatusAsync(HttpStatusCode.BadRequest, response);
            Assert.Contains("Back in 20 minutes.", await response.Content.ReadAsStringAsync());
        });
    }

    /// <summary>
    /// The pause must not quietly become permanent — this is the half that
    /// proves the tap turns back off.
    /// </summary>
    [Fact]
    public async Task Resuming_lets_orders_through_again()
    {
        using var client = CreateClient();

        await WhilePausedAsync("Slammed.", () => Task.CompletedTask);

        var response = await PostOrderAsync(client);
        await AssertStatusAsync(HttpStatusCode.Created, response);
    }

    /// <summary>
    /// A 400 the checkout cannot render is a customer staring at a form
    /// that refuses to submit and says nothing.
    ///
    /// Checkout.tsx renders `errors._`, `errors.Items` and per-field
    /// entries. A whole-object rule has no field, so the key it lands
    /// under is the thing this asserts.
    /// </summary>
    [Fact]
    public async Task The_refusal_lands_under_a_key_the_checkout_actually_renders()
    {
        using var client = CreateClient();

        await WhilePausedAsync("Back in 20 minutes.", async () =>
        {
            var response = await PostOrderAsync(client);
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblem>(Json);

            Assert.NotNull(problem?.Errors);

            var keys = string.Join(", ", problem!.Errors.Keys.Select(k => $"\"{k}\""));

            Assert.True(
                problem.Errors.ContainsKey("_"),
                $"Checkout renders errors._ and errors.Items. Actual keys: [{keys}]");

            Assert.Contains("Back in 20 minutes.", problem.Errors["_"]);
        });
    }

    /// <summary>
    /// A barista pausing at 07:40 on a Saturday will not stop to type a
    /// reason. The customer still has to be told something true.
    /// </summary>
    [Fact]
    public async Task A_pause_without_a_reason_still_explains_itself()
    {
        using var client = CreateClient();

        await WhilePausedAsync(null, async () =>
        {
            var response = await PostOrderAsync(client);
            var body = await response.Content.ReadAsStringAsync();

            await AssertStatusAsync(HttpStatusCode.BadRequest, response);
            Assert.Contains(CreateOrderCommandValidator.PausedMessage, body);
        });
    }

    /// <summary>
    /// The two reasons an order can be refused are independent. This is the
    /// one that proves it: the fixture clears trading hours, so the cafe is
    /// open by the clock, and the order must still be refused.
    /// </summary>
    [Fact]
    public async Task The_pause_blocks_even_when_the_cafe_is_open_by_the_clock()
    {
        using var client = CreateClient();

        var before = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);
        Assert.True(before!.IsOpenNow, "The fixture is meant to leave hours unconfigured.");

        await WhilePausedAsync("Paused mid-service.", async () =>
        {
            var status = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);

            Assert.True(status!.IsOpenNow);
            Assert.True(status.OrdersPaused);
            Assert.False(status.IsAcceptingOrders);

            await AssertStatusAsync(HttpStatusCode.BadRequest, await PostOrderAsync(client));
        });
    }

    [Fact]
    public async Task The_public_status_reports_the_pause_and_its_reason()
    {
        using var client = CreateClient();

        await WhilePausedAsync("Machine is down.", async () =>
        {
            var status = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);

            Assert.True(status!.OrdersPaused);
            Assert.Equal("Machine is down.", status.PauseReason);
            Assert.False(status.IsAcceptingOrders);
        });

        var after = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);

        Assert.False(after!.OrdersPaused);
        // Resuming clears the reason, or a later pause would inherit stale
        // words: "back in 20 minutes" from an hour ago.
        Assert.Null(after.PauseReason);
        Assert.True(after.IsAcceptingOrders);
    }

    [Fact]
    public async Task Pausing_twice_is_the_same_state_not_a_conflict()
    {
        using var admin = await CreateAdminClientAsync();

        try
        {
            var first = await SetPauseAsync(admin, true, "First.");
            var second = await SetPauseAsync(admin, true, "Second.");

            await AssertStatusAsync(HttpStatusCode.OK, first);
            await AssertStatusAsync(HttpStatusCode.OK, second);
        }
        finally
        {
            await SetPauseAsync(admin, false, null);
        }
    }

    [Fact]
    public async Task Only_an_authenticated_admin_can_pause()
    {
        using var anonymous = CreateClient();

        var response = await anonymous.PutAsJsonAsync(
            "/api/admin/shop/order-pause", new { paused = true }, Json);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        // And the cafe is still running: a refused request must not have
        // been half-applied.
        var status = await anonymous.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);
        Assert.True(status!.IsAcceptingOrders);
    }

    /// <summary>
    /// The S1 gate applies here too: a token minted before the first
    /// password rotation reaches no admin endpoint but the rotation.
    /// </summary>
    [Fact]
    public async Task A_temporary_password_token_cannot_pause()
    {
        using var client = CreateClient();

        var session = await LoginAsync(
            client, GloryCafeApiFixture.AdminEmail, GloryCafeApiFixture.AdminSeedPassword);

        Assert.True(session.MustChangePassword);
        Authorize(client, session.AccessToken);

        var response = await client.PutAsJsonAsync(
            "/api/admin/shop/order-pause", new { paused = true }, Json);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_reason_longer_than_the_column_is_rejected_not_truncated()
    {
        using var admin = await CreateAdminClientAsync();

        var response = await SetPauseAsync(admin, true, new string('x', 201));

        await AssertStatusAsync(HttpStatusCode.BadRequest, response);

        // The failed call must not have paused the cafe on its way out.
        using var client = CreateClient();
        var status = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);
        Assert.True(status!.IsAcceptingOrders);
    }

    /// <summary>
    /// Pauses, runs the body, and resumes whatever happens. The finally is
    /// the important part: this state is shared by the whole collection.
    /// </summary>
    private async Task WhilePausedAsync(string? reason, Func<Task> body)
    {
        using var admin = await CreateAdminClientAsync();

        await AssertStatusAsync(HttpStatusCode.OK, await SetPauseAsync(admin, true, reason));

        try
        {
            await body();
        }
        finally
        {
            await SetPauseAsync(admin, false, null);
        }
    }

    private Task<HttpResponseMessage> SetPauseAsync(HttpClient admin, bool paused, string? reason) =>
        admin.PutAsJsonAsync("/api/admin/shop/order-pause", new { paused, reason }, Json);

    private async Task<HttpResponseMessage> PostOrderAsync(HttpClient client)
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
                customerFirstName = "Pause",
                customerLastName = "Tester",
                customerPhone = "+61 400 000 000",
                customerEmail = (string?)null,
                estimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
                items = new[] { new { productId, quantity = 1 } },
            },
            Json);
    }

    private record ValidationProblem(Dictionary<string, string[]> Errors);

    private record ShopStatus(
        bool IsOpenNow,
        bool OrdersPaused,
        string? PauseReason,
        bool IsAcceptingOrders);
}
