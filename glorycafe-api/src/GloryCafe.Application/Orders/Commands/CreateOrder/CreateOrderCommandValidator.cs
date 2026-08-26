using FluentValidation;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using Microsoft.Extensions.Options;

namespace GloryCafe.Application.Orders.Commands.CreateOrder;

public class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
{
    public const int MinimumPickupMinutes = 10;
    public const int MaximumPickupHours = 24;

    /// <summary>
    /// Cap per product across the whole order, not per line. Two lines of
    /// 60 of the same coffee each passed the per-line rule and then
    /// consolidated to 120 in OrderPricing, so the cap could be stepped
    /// over by splitting the request. (GC-007 · C12)
    /// </summary>
    public const int MaxQuantityPerProduct = 99;

    private readonly IClock _clock;
    private readonly OpeningHoursSettings _hours;
    private readonly IShopAvailability _availability;

    // The clock is injected rather than read statically so the pickup
    // rules are testable and agree with the handler, which has always
    // used IClock. Previously these checks called DateTime.UtcNow
    // directly. (GC-007 · C6)
    public CreateOrderCommandValidator(
        IClock clock,
        IOptions<OpeningHoursSettings> hours,
        IShopAvailability availability)
    {
        _clock = clock;
        _hours = hours.Value;
        _availability = availability;

        // First rule in the file, and deliberately: when the barista has
        // stopped taking orders, nothing else about the request matters,
        // and naming trading hours or a pickup window would send the
        // customer to fix something that was never the problem.
        //
        // It lives here, beside the opening-hours check, because those two
        // are the same kind of rule — "can this order be placed at all" —
        // and splitting them across a validator and a handler is how the
        // two end up disagreeing. (GC-007 · C9 sibling)
        RuleFor(x => x)
            .CustomAsync(ValidateOrdersAreOpenAsync);

        RuleFor(x => x.CustomerFirstName)
            .NotEmpty().WithMessage("First name is required.")
            .MaximumLength(100);

        RuleFor(x => x.CustomerLastName)
            .NotEmpty().WithMessage("Last name is required.")
            .MaximumLength(100);

        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.CustomerPhone) || !string.IsNullOrWhiteSpace(x.CustomerEmail))
            .WithName("Contact")
            .WithMessage("At least one contact method (phone or email) is required.");

        When(x => !string.IsNullOrWhiteSpace(x.CustomerEmail), () =>
        {
            RuleFor(x => x.CustomerEmail!)
                .EmailAddress().WithMessage("Email format is invalid.")
                .MaximumLength(200);
        });

        When(x => !string.IsNullOrWhiteSpace(x.CustomerPhone), () =>
        {
            RuleFor(x => x.CustomerPhone!)
                .Matches(@"^\+?[0-9 \-]{6,20}$")
                .WithMessage("Phone format is invalid.");
        });

        RuleFor(x => x.EstimatedPickupTime)
            .Must(BeAtLeastMinimumMinutesAhead)
            .WithMessage($"Pickup time must be at least {MinimumPickupMinutes} minutes from now.")
            .Must(BeWithinMaximumWindow)
            .WithMessage($"Pickup time cannot be more than {MaximumPickupHours} hours from now.")
            // Runs last: a relative-window failure is the more useful
            // message, and there is no point naming trading hours for a
            // time that was never going to be accepted anyway.
            .Custom(ValidateOpeningHours);

        RuleFor(x => x.Items)
            .NotNull().WithMessage("Items are required.")
            .Must(items => items != null && items.Count > 0)
            .WithMessage("At least one item is required.")
            .Must(items => items == null || items.Count <= 50)
            .WithMessage("An order cannot contain more than 50 line items.")
            // Rejected rather than clamped: silently capping would hand
            // the customer fewer coffees than they asked for and charge
            // accordingly, which is worse than telling them.
            .Must(NoProductExceedsTheQuantityCap)
            .WithMessage($"No single product may exceed {MaxQuantityPerProduct} in one order.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0);
            item.RuleFor(i => i.Quantity)
                .GreaterThan(0).WithMessage("Quantity must be greater than zero.")
                .LessThanOrEqualTo(MaxQuantityPerProduct)
                .WithMessage($"Quantity per line cannot exceed {MaxQuantityPerProduct}.");
        });
    }

    /// <summary>
    /// Sums as <c>long</c>. Enumerable.Sum(int) is checked, so two lines
    /// near int.MaxValue threw OverflowException here — turning a request
    /// this rule exists to REJECT into a 500 instead of the 400 it should
    /// have produced. This runs on unvalidated input: the per-line cap is
    /// a sibling rule, not a precondition.
    /// </summary>
    private static bool NoProductExceedsTheQuantityCap(IReadOnlyList<CreateOrderItemDto>? items)
        => items is null || items
            .GroupBy(i => i.ProductId)
            .All(group => group.Sum(i => (long)i.Quantity) <= MaxQuantityPerProduct);

    /// <summary>
    /// The default message matters more than it looks. The reason is
    /// optional — a barista pausing at 7:40 on a Saturday is not going to
    /// type one — so the customer must still be told something true and
    /// useful when the field is empty.
    /// </summary>
    public const string PausedMessage =
        "The cafe has paused online orders for the moment. Please try again shortly.";

    private async Task ValidateOrdersAreOpenAsync(
        CreateOrderCommand command,
        ValidationContext<CreateOrderCommand> context,
        CancellationToken cancellationToken)
    {
        var pause = await _availability.GetAsync(cancellationToken);

        if (!pause.IsPaused)
            return;

        context.AddFailure(string.IsNullOrWhiteSpace(pause.Reason)
            ? PausedMessage
            : pause.Reason);
    }

    private bool BeAtLeastMinimumMinutesAhead(DateTime pickup)
        => pickup.ToUniversalTime() >= _clock.UtcNow.AddMinutes(MinimumPickupMinutes);

    private bool BeWithinMaximumWindow(DateTime pickup)
        => pickup.ToUniversalTime() <= _clock.UtcNow.AddHours(MaximumPickupHours);

    private void ValidateOpeningHours(
        DateTime pickup,
        ValidationContext<CreateOrderCommand> context)
    {
        // Only meaningful once the pickup is inside the relative window;
        // otherwise the customer gets two messages about the same field.
        if (!BeAtLeastMinimumMinutesAhead(pickup) || !BeWithinMaximumWindow(pickup))
            return;

        var result = PickupWindow.Check(pickup.ToUniversalTime(), _hours, _clock);

        if (!result.IsWithinOpeningHours)
            context.AddFailure(result.Reason!);
    }
}
