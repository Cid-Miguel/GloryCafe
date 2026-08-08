using FluentValidation;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductImage;

public class SetProductImageCommandValidator : AbstractValidator<SetProductImageCommand>
{
    public SetProductImageCommandValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);

        // Null clears the image, which is a legitimate operation. A
        // non-null value must be a path this application produced: it is
        // rendered into an <img src> and stored, so an absolute URL here
        // would let an admin point product images at an arbitrary host.
        When(x => x.ImageUrl is not null, () =>
        {
            RuleFor(x => x.ImageUrl!)
                .NotEmpty()
                .MaximumLength(500)
                .Must(url => url.StartsWith("/uploads/", StringComparison.Ordinal))
                .WithMessage("Image URL must be a path produced by this application.")
                .Must(url => !url.Contains("..", StringComparison.Ordinal))
                .WithMessage("Image URL must not contain path traversal segments.");
        });
    }
}
