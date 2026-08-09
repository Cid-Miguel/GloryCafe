using FluentValidation;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductImage;

public class SetProductImageCommandValidator : AbstractValidator<SetProductImageCommand>
{
    /// <summary>
    /// <c>folder/name.ext</c>, lowercase, one slash, nothing else. This is
    /// exactly the shape <see cref="Common.Interfaces.IFileStorage"/>
    /// produces, and it rejects by construction the things that matter: an
    /// absolute URL (no scheme can match), a traversal segment (".." is not
    /// alphanumeric), a leading slash, and a Windows path separator.
    /// </summary>
    private const string StorageKeyPattern = @"^[a-z0-9_-]+/[a-z0-9]+\.[a-z0-9]+$";

    public SetProductImageCommandValidator()
    {
        RuleFor(x => x.ProductId).GreaterThan(0);

        // Null clears the image, which is a legitimate operation.
        When(x => x.StorageKey is not null, () =>
        {
            RuleFor(x => x.StorageKey!)
                .NotEmpty()
                .MaximumLength(500)
                .Matches(StorageKeyPattern)
                .WithMessage(
                    "Image must be identified by a storage key this application produced, " +
                    "in the form 'folder/name.ext'.");
        });
    }
}
