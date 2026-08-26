using FluentValidation;

namespace GloryCafe.Application.Admin.Shop.Commands.SetOrderPause;

public class SetOrderPauseCommandValidator : AbstractValidator<SetOrderPauseCommand>
{
    /// <summary>Matches the column, so a long reason is a 400 and not a 500.</summary>
    public const int MaxReasonLength = 200;

    public SetOrderPauseCommandValidator()
    {
        // This text is shown to customers on the public storefront. The
        // length is capped, not the content: React escapes what it renders,
        // so the risk is not injection but an operator publishing something
        // they did not realise was public. The admin form says so.
        RuleFor(x => x.Reason)
            .MaximumLength(MaxReasonLength)
            .WithMessage($"The reason cannot be longer than {MaxReasonLength} characters.");
    }
}
