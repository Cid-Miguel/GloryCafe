using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Admin.Products.Commands.UpdateProduct;

public class UpdateProductCommandHandler : IRequestHandler<UpdateProductCommand>
{
    private readonly IApplicationDbContext _db;

    public UpdateProductCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task Handle(UpdateProductCommand request, CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
            throw new NotFoundException(nameof(Product), request.Id);

        if (product.CategoryId != request.CategoryId)
        {
            var categoryExists = await _db.Categories
                .AnyAsync(c => c.Id == request.CategoryId, cancellationToken);

            if (!categoryExists)
                throw new NotFoundException(nameof(Category), request.CategoryId);

            product.CategoryId = request.CategoryId;
        }

        product.Name = request.Name.Trim();
        product.Description = request.Description.Trim();
        product.Price = request.Price;
        product.IsAvailable = request.IsAvailable;

        // ORIGINAL value, not current. EF puts the original into the
        // UPDATE's WHERE clause; assigning the property normally would set
        // the current value, which it would try to WRITE to a column
        // PostgreSQL owns — and compare against nothing. The distinction is
        // the whole mechanism. (GC-007 · C2)
        _db.Entry(product).Property(p => p.Version).OriginalValue = request.Version;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Zero rows matched the version the editor was working from, so
            // someone saved in between. Refusing is the point: the
            // alternative is this request quietly reverting their work.
            throw new ConcurrencyException("product");
        }
    }
}
