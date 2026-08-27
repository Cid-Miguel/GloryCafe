using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using GloryCafe.Domain.Enums;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Orders;

/// <summary>
/// The one line the owner reads: how the morning is going.
///
/// Every test runs against a host whose "today" is a date it invents,
/// because the rest of the suite is placing real orders on the real today
/// and a summary that counted those would pass or fail depending on what
/// ran before it.
/// </summary>
public class TodaySummaryTests : ApiTestBase
{
    public TodaySummaryTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task It_counts_and_totals_the_orders_placed_today()
    {
        var day = new DateOnly(2031, 3, 4);
        using var factory = FactoryAt(day);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        await SeedOrderAsync(day, 4.50m, OrderStatus.Completed);
        await SeedOrderAsync(day, 6.25m, OrderStatus.Ready);
        await SeedOrderAsync(day, 9.00m, OrderStatus.Pending);

        var summary = await GetAsync(admin);

        Assert.Equal(day, summary.Date);
        Assert.Equal(3, summary.OrderCount);
        Assert.Equal(19.75m, summary.Total);
    }

    /// <summary>
    /// Yesterday's takings in today's line would be worse than no line at
    /// all: the owner would act on it.
    /// </summary>
    [Fact]
    public async Task Orders_from_other_days_are_not_counted()
    {
        var day = new DateOnly(2031, 3, 6);
        using var factory = FactoryAt(day);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        await SeedOrderAsync(day, 5.00m, OrderStatus.Completed);
        await SeedOrderAsync(day.AddDays(-1), 99.00m, OrderStatus.Completed);
        await SeedOrderAsync(day.AddDays(1), 77.00m, OrderStatus.Completed);

        var summary = await GetAsync(admin);

        Assert.Equal(1, summary.OrderCount);
        Assert.Equal(5.00m, summary.Total);
    }

    /// <summary>
    /// With payment at the counter the total is what was ordered, and this
    /// is the gap: how much of it is still on the bench.
    /// </summary>
    [Fact]
    public async Task Outstanding_counts_everything_not_yet_handed_over()
    {
        var day = new DateOnly(2031, 3, 8);
        using var factory = FactoryAt(day);
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        await SeedOrderAsync(day, 1m, OrderStatus.Pending);
        await SeedOrderAsync(day, 1m, OrderStatus.Preparing);
        await SeedOrderAsync(day, 1m, OrderStatus.Ready);
        await SeedOrderAsync(day, 1m, OrderStatus.Completed);
        await SeedOrderAsync(day, 1m, OrderStatus.Completed);

        var summary = await GetAsync(admin);

        Assert.Equal(5, summary.OrderCount);
        Assert.Equal(3, summary.Outstanding);
    }

    /// <summary>05:31 on a quiet Tuesday. Zeros, not an error and not a null.</summary>
    [Fact]
    public async Task A_day_with_no_orders_reports_zeros()
    {
        using var factory = FactoryAt(new DateOnly(2031, 3, 10));
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        var summary = await GetAsync(admin);

        Assert.Equal(0, summary.OrderCount);
        Assert.Equal(0m, summary.Total);
        Assert.Equal(0, summary.Outstanding);
    }

    /// <summary>
    /// The C8 class of defect, which this project has been bitten by once
    /// already.
    ///
    /// At 23:00 UTC it is already tomorrow in Brisbane. A summary built on
    /// the server's date would report the previous day's orders through the
    /// first ten hours of every trading day — and those are the busy ones,
    /// since 05:30 Brisbane is 19:30 UTC.
    ///
    /// Stopping the clock at that instant is what makes the difference
    /// visible. Against the real clock the two dates agree for most of the
    /// day and the bug hides.
    /// </summary>
    [Fact]
    public async Task Today_means_Brisbane_today_and_not_the_servers()
    {
        // 2031-03-11 23:00 UTC == 2031-03-12 09:00 in Brisbane.
        var instant = new DateTime(2031, 3, 11, 23, 0, 0, DateTimeKind.Utc);

        using var factory = FactoryWithClock(new StoppedClock { UtcNow = instant });
        using var admin = await CreateAdminClientAsync(factory.CreateClient());

        var brisbaneToday = new DateOnly(2031, 3, 12);
        var serversToday = new DateOnly(2031, 3, 11);

        Assert.NotEqual(brisbaneToday, serversToday);

        await SeedOrderAsync(brisbaneToday, 8.00m, OrderStatus.Pending);
        await SeedOrderAsync(serversToday, 50.00m, OrderStatus.Completed);

        var summary = await GetAsync(admin);

        Assert.Equal(brisbaneToday, summary.Date);
        Assert.Equal(1, summary.OrderCount);
        Assert.Equal(8.00m, summary.Total);
    }

    [Fact]
    public async Task The_summary_requires_authentication()
    {
        using var anonymous = CreateClient();

        var response = await anonymous.GetAsync("/api/admin/orders/today");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<TodaySummary> GetAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<TodaySummary>("/api/admin/orders/today", Json))!;

    /// <summary>A host whose "today" is the given business date.</summary>
    private WebApplicationFactory<Program> FactoryAt(DateOnly day)
    {
        // 09:00 Brisbane on that date, expressed in UTC.
        var utc = new DateTimeOffset(day.Year, day.Month, day.Day, 9, 0, 0, TimeSpan.FromHours(10))
            .UtcDateTime;

        return FactoryWithClock(new StoppedClock { UtcNow = utc });
    }

    private WebApplicationFactory<Program> FactoryWithClock(IClock clock) =>
        Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(clock)));

    /// <summary>
    /// Written straight to the database with an explicit OrderDate. Going
    /// through POST /api/orders would date every order "now" and leave
    /// nothing to compare against.
    /// </summary>
    private async Task SeedOrderAsync(DateOnly date, decimal total, OrderStatus status)
    {
        await WriteAsync(async db =>
        {
            // The unique index on (OrderDate, DailyOrderNumber) is real, so
            // seeded rows have to respect it.
            var lastNumber = await db.Orders
                .Where(o => o.OrderDate == date)
                .Select(o => (int?)o.DailyOrderNumber)
                .MaxAsync() ?? 0;

            db.Orders.Add(new Order
            {
                CustomerFirstName = "Summary",
                CustomerLastName = "Seed",
                CustomerPhone = "+61 400 000 000",
                EstimatedPickupTime = DateTime.UtcNow.AddMinutes(30),
                Status = status,
                OrderDate = date,
                DailyOrderNumber = lastNumber + 1,
                PublicToken = Guid.NewGuid().ToString("N"),
                TotalAmount = total,
                CreatedAt = DateTime.UtcNow,
            });
        });
    }

    /// <summary>
    /// Performs the real timezone conversion rather than returning its
    /// input — a fake that skipped it would make the very bug under test
    /// invisible.
    /// </summary>
    private sealed class StoppedClock : IClock
    {
        private static readonly TimeZoneInfo Brisbane =
            TimeZoneInfo.FindSystemTimeZoneById("Australia/Brisbane");

        public DateTime UtcNow { get; init; }

        public DateOnly TodayInBusinessTimeZone => DateOnly.FromDateTime(ToBusinessTime(UtcNow));

        public DateTime ToBusinessTime(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(utc, DateTimeKind.Utc), Brisbane);
    }

    private record TodaySummary(DateOnly Date, int OrderCount, decimal Total, int Outstanding);
}
