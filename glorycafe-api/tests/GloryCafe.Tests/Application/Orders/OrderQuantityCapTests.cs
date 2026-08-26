using GloryCafe.Application.Common.Shop;
using GloryCafe.Application.Orders.Commands.CreateOrder;
using GloryCafe.Tests.Fakes;
using Microsoft.Extensions.Options;

namespace GloryCafe.Tests.Application.Orders;

/// <summary>
/// C12. The per-line cap of 99 could be stepped over by splitting one
/// product across lines: two lines of 60 each passed, then consolidated
/// to 120 in OrderPricing.
/// </summary>
public class OrderQuantityCapTests
{
    private readonly FakeClock _clock = new();

    private CreateOrderCommandValidator Validator() =>
        new(_clock, Options.Create(new OpeningHoursSettings()), FakeShopAvailability.Running());

    private CreateOrderCommand Order(params (int ProductId, int Quantity)[] items)
        => new(
            CustomerFirstName: "Ada",
            CustomerLastName: "Lovelace",
            CustomerPhone: null,
            CustomerEmail: "ada@example.com",
            EstimatedPickupTime: _clock.UtcNow.AddMinutes(30),
            Items: items.Select(i => new CreateOrderItemDto(i.ProductId, i.Quantity)).ToList());

    [Fact]
    public async Task Splitting_one_product_across_lines_cannot_exceed_the_cap()
    {
        var result = await Validator().ValidateAsync(Order((1, 60), (1, 60)));

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.ErrorMessage.Contains("99"));
    }

    [Fact]
    public async Task Many_small_lines_of_one_product_cannot_exceed_the_cap()
    {
        var lines = Enumerable.Range(0, 20).Select(_ => (1, 10)).ToArray();

        Assert.False((await Validator().ValidateAsync(Order(lines))).IsValid);
    }

    [Fact]
    public async Task Split_lines_summing_exactly_to_the_cap_are_accepted()
    {
        Assert.True((await Validator().ValidateAsync(Order((1, 50), (1, 49)))).IsValid);
    }

    /// <summary>
    /// The cap is per product, not per order: a large mixed order is
    /// legitimate and must not be caught by this rule.
    /// </summary>
    [Fact]
    public async Task Different_products_each_up_to_the_cap_are_accepted()
    {
        Assert.True((await Validator().ValidateAsync(Order((1, 99), (2, 99), (3, 99)))).IsValid);
    }

    /// <summary>
    /// Consolidation itself is still correct — C12 is about the cap, not
    /// about grouping, which OrderPricingTests already covers.
    /// </summary>
    [Fact]
    public async Task A_single_line_over_the_cap_is_still_rejected()
    {
        Assert.False((await Validator().ValidateAsync(Order((1, 100)))).IsValid);
    }

    /// <summary>
    /// This rule runs on unvalidated input — the per-line cap is a
    /// sibling rule, not a precondition — so it must survive hostile
    /// quantities rather than throwing. Summing as int was checked
    /// arithmetic, so this pair turned a request the rule exists to
    /// reject into a 500.
    /// </summary>
    [Fact]
    public async Task Quantities_that_would_overflow_are_rejected_not_thrown()
    {
        var result = await Validator().ValidateAsync(Order((1, int.MaxValue), (1, int.MaxValue)));

        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public async Task Extreme_single_quantities_are_rejected_not_thrown(int quantity)
    {
        Assert.False((await Validator().ValidateAsync(Order((1, quantity)))).IsValid);
    }

    [Fact]
    public async Task Negative_quantities_cannot_offset_an_oversized_line()
    {
        // 150 + (-60) sums to 90, under the cap — but the negative line
        // is invalid on its own and must not buy the oversized one a pass.
        Assert.False((await Validator().ValidateAsync(Order((1, 150), (1, -60)))).IsValid);
    }
}
