using FluentValidation;

namespace GloryCafe.Application.Admin.Categories.Commands.DeleteCategory;

public class DeleteCategoryCommandValidator : AbstractValidator<DeleteCategoryCommand>
{
    // Without this, id 0 or a negative reached the database and came back
    // as a 404 — correct by accident. A 400 says what is actually wrong.
    // (GC-007 · C13)
    public DeleteCategoryCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
    }
}
