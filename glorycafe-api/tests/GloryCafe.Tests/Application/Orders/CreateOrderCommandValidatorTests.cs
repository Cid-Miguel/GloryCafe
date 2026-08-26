using GloryCafe.Application.Common.Shop;
using GloryCafe.Application.Orders.Commands.CreateOrder;
using GloryCafe.Tests.Fakes;
using Microsoft.Extensions.Options;

namespace GloryCafe.Tests.Application.Orders;

public class CreateOrderCommandValidatorTests
{
    // 2026-08-05 23:00 UTC == Thursday 2026-08-06 09:00 Brisbane.
    private readonly FakeClock _clock = new();

    /// <summary>Mon–Sat 05:30–13:30, Sunday closed, last order 15 min before close.</summary>
    private static OpeningHoursSettings TradingHours() => new()
    {
        LastOrderMinutesBeforeClose = 15,
        Days = new List<OpeningHoursDay>
        {
            new() { Day = DayOfWeek.Monday, Opens = "05:30", Closes = "13:30" },
            new() { Day = DayOfWeek.Tuesday, Opens = "05:30", Closes = "13:30" },
            new() { Day = DayOfWeek.Wednesday, Opens = "05:30", Closes = "13:30" },
            new() { Day = DayOfWeek.Thursday, Opens = "05:30", Closes = "13:30" },
            new() { Day = DayOfWeek.Friday, Opens = "05:30", Closes = "13:30" },
            new() { Day = DayOfWeek.Saturday, Opens = "07:30", Closes = "13:30" },
        },
    };

    private CreateOrderCommandValidator Validator(
        OpeningHoursSettings? hours = null,
        FakeShopAvailability? availability = null) =>
        new(
            _clock,
            Options.Create(hours ?? new OpeningHoursSettings()),
            availability ?? FakeShopAvailability.Running());

    /// <summary>Builds a pickup at a given Brisbane wall-clock instant.</summary>
    private static CreateOrderCommand CommandForBrisbane(
        int year, int month, int day, int hour, int minute)
    {
        var brisbane = new DateTimeOffset(
            year, month, day, hour, minute, 0, TimeSpan.FromHours(10));

        return Command(brisbane.UtcDateTime);
    }

    private static CreateOrderCommand Command(DateTime pickupUtc, int quantity = 1)
        => new(
            CustomerFirstName: "Ada",
            CustomerLastName: "Lovelace",
            CustomerPhone: null,
            CustomerEmail: "ada@example.com",
            EstimatedPickupTime: pickupUtc,
            Items: new[] { new CreateOrderItemDto(1, quantity) });

    // ── Quantity ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public async Task Validate_AcceptsQuantitiesWithinAllowedRange(int quantity)
    {
        var command = Command(_clock.UtcNow.AddMinutes(30), quantity);
        Assert.True((await Validator().ValidateAsync(command)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100)]
    public async Task Validate_RejectsQuantitiesOutsideAllowedRange(int quantity)
    {
        var command = Command(_clock.UtcNow.AddMinutes(30), quantity);
        Assert.False((await Validator().ValidateAsync(command)).IsValid);
    }

    // ── Relative window (C6: uses IClock, not DateTime.UtcNow) ─────────

    [Fact]
    public async Task Validate_RejectsPickupSoonerThanTheMinimum()
    {
        var command = Command(_clock.UtcNow.AddMinutes(5));
        Assert.False((await Validator().ValidateAsync(command)).IsValid);
    }

    [Fact]
    public async Task Validate_RejectsPickupBeyondTheMaximumWindow()
    {
        var command = Command(_clock.UtcNow.AddHours(25));
        Assert.False((await Validator().ValidateAsync(command)).IsValid);
    }

    /// <summary>
    /// The rules now read the injected clock. If they still called
    /// DateTime.UtcNow this passes by accident today and breaks whenever
    /// the suite runs far from the fake instant — which is the whole
    /// point of C6.
    /// </summary>
    [Fact]
    public async Task Validate_MeasuresTheWindowAgainstTheInjectedClock()
    {
        _clock.UtcNow = new DateTime(2030, 3, 14, 22, 0, 0, DateTimeKind.Utc);

        var command = Command(_clock.UtcNow.AddMinutes(30));

        Assert.True((await Validator().ValidateAsync(command)).IsValid);
    }

    // ── Opening hours (C7) ────────────────────────────────────────────

    // NOTE for every test below: the fake clock is Thursday 2026-08-06
    // 09:00 Brisbane. A pickup must be at least 10 minutes AFTER that and
    // within 24 hours of it, or the relative-window rules reject it first
    // and the opening-hours branch is never reached — the test would then
    // pass for the wrong reason.

    [Fact]
    public async Task Validate_AcceptsAPickupDuringTradingHours()
    {
        // Thursday 10:00 Brisbane — an hour after the clock.
        var command = CommandForBrisbane(2026, 8, 6, 10, 0);
        Assert.True((await Validator(TradingHours()).ValidateAsync(command)).IsValid);
    }

    [Fact]
    public async Task Validate_RejectsAPickupOnASundayWhenTheCafeIsClosed()
    {
        // Sunday 2026-08-09 09:00 Brisbane, well inside the 24h window
        // from the fake clock's Thursday 09:00.
        _clock.UtcNow = new DateTimeOffset(2026, 8, 8, 20, 0, 0, TimeSpan.FromHours(10)).UtcDateTime;

        var command = CommandForBrisbane(2026, 8, 9, 9, 0);

        var result = await Validator(TradingHours()).ValidateAsync(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("Sunday"));
    }

    [Fact]
    public async Task Validate_RejectsAPickupBeforeOpening()
    {
        // Friday 04:00 Brisbane — the cafe opens at 05:30.
        _clock.UtcNow = new DateTimeOffset(2026, 8, 6, 20, 0, 0, TimeSpan.FromHours(10)).UtcDateTime;

        var command = CommandForBrisbane(2026, 8, 7, 4, 0);

        Assert.False((await Validator(TradingHours()).ValidateAsync(command)).IsValid);
    }

    /// <summary>
    /// 13:20 is before the 13:30 close but inside the 15-minute
    /// last-order buffer, so nobody would be there to hand it over.
    /// </summary>
    [Fact]
    public async Task Validate_RejectsAPickupInsideTheLastOrderBuffer()
    {
        var command = CommandForBrisbane(2026, 8, 6, 13, 20);
        Assert.False((await Validator(TradingHours()).ValidateAsync(command)).IsValid);
    }

    [Fact]
    public async Task Validate_AcceptsAPickupExactlyAtTheLastOrderTime()
    {
        // 13:15 = close (13:30) minus the buffer.
        var command = CommandForBrisbane(2026, 8, 6, 13, 15);
        Assert.True((await Validator(TradingHours()).ValidateAsync(command)).IsValid);
    }

    [Fact]
    public async Task Validate_RejectsAPickupOnAConfiguredClosedDate()
    {
        var hours = TradingHours();
        hours.ClosedDates.Add("2026-08-06");

        // 10:00, not 09:00: at 09:00 the relative-window rule would reject
        // it first and this would never exercise the closed-date branch.
        var command = CommandForBrisbane(2026, 8, 6, 10, 0);

        var result = await Validator(hours).ValidateAsync(command);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("closed on that date"));
    }

    /// <summary>
    /// An unconfigured section must not start rejecting orders — the
    /// deployment that has not filled in its hours yet keeps working.
    /// </summary>
    [Fact]
    public async Task Validate_IgnoresOpeningHoursWhenNoneAreConfigured()
    {
        // Friday 03:00 Brisbane: 18 hours ahead of the clock so the
        // relative window accepts it, and before the 05:30 open so the
        // configured-hours rule would reject it.
        var command = CommandForBrisbane(2026, 8, 7, 3, 0);

        Assert.False((await Validator(TradingHours()).ValidateAsync(command)).IsValid);
        Assert.True((await Validator().ValidateAsync(command)).IsValid);
    }
}
