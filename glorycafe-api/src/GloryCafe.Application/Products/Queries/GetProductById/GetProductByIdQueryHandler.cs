using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Products.Queries.GetProducts;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Products.Queries.GetProductById;

public class GetProductByIdQueryHandler
    : IRequestHandler<GetProductByIdQuery, ProductDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IImageUrlBuilder _imageUrls;

    public GetProductByIdQueryHandler(IApplicationDbContext db, IImageUrlBuilder imageUrls)
    {
        _db = db;
        _imageUrls = imageUrls;
    }

    public async Task<ProductDto> Handle(
        GetProductByIdQuery request,
        CancellationToken cancellationToken)
    {
        var baseUrl = _imageUrls.PublicBaseUrl;

        var product = await _db.Products
            .AsNoTracking()
            .Where(p => p.Id == request.Id)
            .Select(p => new ProductDto(
                p.Id,
                p.Name,
                p.Description,
                p.Price,
                p.ImageStorageKey == null ? null : baseUrl + "/" + p.ImageStorageKey,
                p.IsAvailable,
                p.CategoryId,
                p.Category.Name))
            .FirstOrDefaultAsync(cancellationToken);

        if (product is null)
            throw new NotFoundException(nameof(Domain.Entities.Product), request.Id);

        return product;
    }
}
