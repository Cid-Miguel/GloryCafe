using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Shop;

/// <summary>
/// C7 over HTTP. Each test builds its own host with both the trading
/// hours AND the clock pinned, so the outcome never depends on the day
/// the suite happens to run — the failure that exposed this gap was the
/// whole suite going red on a Sunday.
/// </summary>
public class ShopHoursTests : ApiTestBase
{
    public ShopHoursTests(GloryCafeApiFixture fixture) : base(fixture) { }

    /// <summary>Mon–Sat 05:30–13:30, Sunday closed, last order 15 min before close.</summary>
    private static OpeningHoursSettings TradingHours() => new()
    {
        LastOrderMinutesBeforeClose = 15,
        Days = Enum.GetValues<DayOfWeek>()
            .Where(d => d != DayOfWeek.Sunday)
            .Select(d => new OpeningHoursDay
            {
                Day = d,
                Opens = d == DayOfWeek.Saturday ? "07:30" : "05:30",
                Closes = "13:30",
            })
            .ToList(),
    };

    /// <summary>A host pinned to a specific Brisbane instant with real trading hours.</summary>
    private WebApplicationFactory<Program> HostAt(DateTimeOffset brisbaneNow) =>
        Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Configure<OpeningHoursSettings>(o =>
                {
                    var hours = TradingHours();
                    o.Days = hours.Days;
                    o.LastOrderMinutesBeforeClose = hours.LastOrderMinutesBeforeClose;
                    o.ClosedDates = hours.ClosedDates;
                });

                services.AddSingleton<IClock>(new PinnedClock(brisbaneNow.UtcDateTime));
            }));

    private static DateTimeOffset Brisbane(int year, int month, int day, int hour, int minute)
        => new(year, month, day, hour, minute, 0, TimeSpan.FromHours(10));

    // ── GET /api/shop/status ──────────────────────────────────────────

    [Fact]
    public async Task Status_reports_open_during_trading_hours()
    {
        // Thursday 09:00 Brisbane.
        using var factory = HostAt(Brisbane(2026, 8, 6, 9, 0));
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);

        Assert.True(status!.IsOpenNow);
        Assert.Null(status.ClosedReason);
        Assert.Equal("13:15", status.LastOrderAt);
    }

    [Fact]
    public async Task Status_reports_closed_on_a_Sunday()
    {
        using var factory = HostAt(Brisbane(2026, 8, 9, 9, 0));
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);

        Assert.False(status!.IsOpenNow);
        Assert.Contains("Sunday", status.ClosedReason);
    }

    [Fact]
    public async Task Status_reports_closed_before_opening()
    {
        // Thursday 04:00 Brisbane — opens at 05:30.
        using var factory = HostAt(Brisbane(2026, 8, 6, 4, 0));
        using var client = factory.CreateClient();

        var status = await client.GetFromJsonAsync<ShopStatus>("/api/shop/status", Json);

        Assert.False(status!.IsOpenNow);
        Assert.Contains("05:30", status.ClosedReason);
    }

    // ── POST /api/orders enforcement ──────────────────────────────────

    [Fact]
    public async Task An_order_for_a_Sunday_pickup_is_rejected()
    {
        // Saturday 10:00 Brisbane; pickup Sunday 09:00, inside the 24h window.
        using var factory = HostAt(Brisbane(2026, 8, 8, 10, 0));
        using var client = factory.CreateClient();

        var response = await PostOrderAsync(client, Brisbane(2026, 8, 9, 9, 0));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Sunday", body);
    }

    [Fact]
    public async Task An_order_inside_trading_hours_is_accepted()
    {
        using var factory = HostAt(Brisbane(2026, 8, 6, 9, 0));
        using var client = factory.CreateClient();

        var response = await PostOrderAsync(client, Brisbane(2026, 8, 6, 10, 0));

        await AssertStatusAsync(HttpStatusCode.Created, response);
    }

    /// <summary>
    /// 13:20 is before the 13:30 close but inside the last-order buffer,
    /// so nobody would be there to hand the order over.
    /// </summary>
    [Fact]
    public async Task An_order_inside_the_last_order_buffer_is_rejected()
    {
        using var factory = HostAt(Brisbane(2026, 8, 6, 9, 0));
        using var client = factory.CreateClient();

        var response = await PostOrderAsync(client, Brisbane(2026, 8, 6, 13, 20));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<HttpResponseMessage> PostOrderAsync(
        HttpClient client,
        DateTimeOffset pickupBrisbane)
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
                customerPhone = "+61 400 000 000",
                customerEmail = (string?)null,
                estimatedPickupTime = pickupBrisbane.UtcDateTime,
                items = new[] { new { productId, quantity = 1 } },
            },
            Json);
    }

    /// <summary>
    /// Real Brisbane conversion, fixed instant. Converting for real rather
    /// than echoing the input is what makes a timezone regression visible.
    /// </summary>
    private sealed class PinnedClock : IClock
    {
        private static readonly TimeZoneInfo BusinessTimeZone =
            TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane");

        public PinnedClock(DateTime utcNow) => UtcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

        public DateTime UtcNow { get; }

        public DateOnly TodayInBusinessTimeZone => DateOnly.FromDateTime(ToBusinessTime(UtcNow));

        public DateTime ToBusinessTime(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(Normalise(utc), BusinessTimeZone);

        // Must match SystemClock exactly, including treating Unspecified
        // as UTC rather than as machine-local — see the note there.
        private static DateTime Normalise(DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };
    }

    private record ShopStatus(
        bool IsOpenNow,
        DateTime BusinessTimeNow,
        string? OpensAt,
        string? ClosesAt,
        string? LastOrderAt,
        string? ClosedReason);
}
