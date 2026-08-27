using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductAvailability;

public class SetProductAvailabilityCommandHandler
    : IRequestHandler<SetProductAvailabilityCommand, bool>
{
    private readonly IApplicationDbContext _db;

    public SetProductAvailabilityCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<bool> Handle(
        SetProductAvailabilityCommand request,
        CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
            throw new NotFoundException(nameof(Product), request.Id);

        product.IsAvailable = request.IsAvailable;

        await _db.SaveChangesAsync(cancellationToken);

        return product.IsAvailable;
    }
}
