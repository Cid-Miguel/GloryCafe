using FluentValidation;
using GloryCafe.Domain.Entities;

namespace GloryCafe.Application.Admin.Products.Commands.CreateProduct;

public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator()
    {
        // Lengths come from the entity so the validator and the column
        // cannot disagree — see Product.NameMaxLength. (GC-007 · C3)
        RuleFor(x => x.Name).NotEmpty().MaximumLength(Product.NameMaxLength);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(Product.DescriptionMaxLength);
        RuleFor(x => x.Price)
            .GreaterThan(0)
            .LessThanOrEqualTo(9999.99m);
        RuleFor(x => x.CategoryId).GreaterThan(0);
    }
}
