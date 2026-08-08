using FluentValidation;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using Microsoft.Extensions.Options;

namespace GloryCafe.Application.Orders.Commands.CreateOrder;

public class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
{
    public const int MinimumPickupMinutes = 10;
    public const int MaximumPickupHours = 24;

    private readonly IClock _clock;
    private readonly OpeningHoursSettings _hours;

    // The clock is injected rather than read statically so the pickup
    // rules are testable and agree with the handler, which has always
    // used IClock. Previously these checks called DateTime.UtcNow
    // directly. (GC-007 · C6)
    public CreateOrderCommandValidator(IClock clock, IOptions<OpeningHoursSettings> hours)
    {
        _clock = clock;
        _hours = hours.Value;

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
            .WithMessage("An order cannot contain more than 50 line items.");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ProductId).GreaterThan(0);
            item.RuleFor(i => i.Quantity)
                .GreaterThan(0).WithMessage("Quantity must be greater than zero.")
                .LessThanOrEqualTo(99).WithMessage("Quantity per line cannot exceed 99.");
        });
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
