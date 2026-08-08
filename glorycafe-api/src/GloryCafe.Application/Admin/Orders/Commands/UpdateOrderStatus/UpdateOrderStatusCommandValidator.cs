using FluentValidation;

namespace GloryCafe.Application.Admin.Orders.Commands.UpdateOrderStatus;

public class UpdateOrderStatusCommandValidator : AbstractValidator<UpdateOrderStatusCommand>
{
    public UpdateOrderStatusCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);

        // Rejects a value outside the enum. Without it, an integer that
        // maps to no member reached the entity and came back as a 409
        // about a transition to a status that does not exist — the
        // lifecycle rule answering for a malformed request.
        RuleFor(x => x.NewStatus)
            .IsInEnum()
            .WithMessage("Unknown order status.");
    }
}
