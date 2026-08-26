using GloryCafe.Application.Common.Shop;
using GloryCafe.Application.Orders.Commands.CreateOrder;
using GloryCafe.Tests.Fakes;
using Microsoft.Extensions.Options;

namespace GloryCafe.Tests.Application.Orders;

/// <summary>
/// The pause rule on its own, without HTTP or a database.
///
/// What these pin down is the part the integration tests cannot see
/// cheaply: which message the customer gets, and that the pause is not
/// entangled with the opening-hours rule sitting beside it.
/// </summary>
public class OrderPauseRuleTests
{
    private readonly FakeClock _clock = new();

    private CreateOrderCommandValidator Validator(FakeShopAvailability availability) =>
        new(_clock, Options.Create(new OpeningHoursSettings()), availability);

    private CreateOrderCommand Order() => new(
        CustomerFirstName: "Ada",
        CustomerLastName: "Lovelace",
        CustomerPhone: null,
        CustomerEmail: "ada@example.com",
        EstimatedPickupTime: _clock.UtcNow.AddMinutes(30),
        Items: new List<CreateOrderItemDto> { new(1, 1) });

    [Fact]
    public async Task A_running_cafe_adds_no_failure_of_its_own()
    {
        var result = await Validator(FakeShopAvailability.Running())
            .ValidateAsync(Order());

        Assert.True(result.IsValid);
    }

    [Fact]
    public async Task A_paused_cafe_refuses_the_order()
    {
        var result = await Validator(FakeShopAvailability.PausedWith("Back at 9."))
            .ValidateAsync(Order());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage == "Back at 9.");
    }

    /// <summary>
    /// The reason is optional and the message must still be usable. An
    /// empty string is the case worth naming: it is what an admin form
    /// sends when the field is left alone.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_pause_without_a_reason_falls_back_to_a_usable_message(string? reason)
    {
        var result = await Validator(FakeShopAvailability.PausedWith(reason))
            .ValidateAsync(Order());

        Assert.False(result.IsValid);
        Assert.Contains(
            result.Errors,
            e => e.ErrorMessage == CreateOrderCommandValidator.PausedMessage);

        // And never a blank message, which is what a naive fallback gives.
        Assert.All(result.Errors, e => Assert.False(string.IsNullOrWhiteSpace(e.ErrorMessage)));
    }

    /// <summary>
    /// The rule reads the pause on every validation rather than caching it.
    /// A barista pausing mid-service must take effect on the very next
    /// order, not on the one after the cache expires.
    /// </summary>
    [Fact]
    public async Task The_pause_takes_effect_on_the_next_order_with_no_restart()
    {
        var availability = FakeShopAvailability.Running();
        var validator = Validator(availability);

        Assert.True((await validator.ValidateAsync(Order())).IsValid);

        await availability.SetAsync(true, "Just paused.", CancellationToken.None);

        Assert.False((await validator.ValidateAsync(Order())).IsValid);

        await availability.SetAsync(false, null, CancellationToken.None);

        Assert.True((await validator.ValidateAsync(Order())).IsValid);
    }
}
