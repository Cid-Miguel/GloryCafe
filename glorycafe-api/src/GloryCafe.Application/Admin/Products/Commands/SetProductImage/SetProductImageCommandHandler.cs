using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductImage;

public class SetProductImageCommandHandler : IRequestHandler<SetProductImageCommand, uint>
{
    private readonly IApplicationDbContext _db;
    private readonly IFileStorage _fileStorage;

    public SetProductImageCommandHandler(IApplicationDbContext db, IFileStorage fileStorage)
    {
        _db = db;
        _fileStorage = fileStorage;
    }

    public async Task<uint> Handle(SetProductImageCommand request, CancellationToken cancellationToken)
    {
        var product = await _db.Products
            .FirstOrDefaultAsync(p => p.Id == request.ProductId, cancellationToken);

        if (product is null)
            throw new NotFoundException(nameof(Product), request.ProductId);

        var previousKey = product.ImageStorageKey;
        product.ImageStorageKey = string.IsNullOrWhiteSpace(request.StorageKey) ? null : request.StorageKey;

        await _db.SaveChangesAsync(cancellationToken);

        // Only after the row is committed: deleting first would leave a
        // product pointing at an object that no longer exists.
        if (!string.IsNullOrWhiteSpace(previousKey) && previousKey != product.ImageStorageKey)
            await _fileStorage.DeleteAsync(previousKey, cancellationToken);

        // Read after saving: PostgreSQL bumped xmin during the UPDATE and
        // EF refreshed the tracked entity, so this is the version the
        // caller now has to save against.
        return product.Version;
    }
}
