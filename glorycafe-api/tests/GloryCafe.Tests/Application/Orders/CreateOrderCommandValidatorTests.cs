using GloryCafe.Application.Orders.Commands.CreateOrder;

namespace GloryCafe.Tests.Application.Orders;

public class CreateOrderCommandValidatorTests
{
    private readonly CreateOrderCommandValidator _validator = new();

    private static CreateOrderCommand CommandWithQuantity(int quantity)
        => new(
            CustomerFirstName: "Ada",
            CustomerLastName: "Lovelace",
            CustomerPhone: null,
            CustomerEmail: "ada@example.com",
            EstimatedPickupTime: DateTime.UtcNow.AddMinutes(30),
            Items: new[] { new CreateOrderItemDto(1, quantity) });

    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public void Validate_AcceptsQuantitiesWithinAllowedRange(int quantity)
    {
        Assert.True(_validator.Validate(CommandWithQuantity(quantity)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100)]
    public void Validate_RejectsQuantitiesOutsideAllowedRange(int quantity)
    {
        Assert.False(_validator.Validate(CommandWithQuantity(quantity)).IsValid);
    }
}
