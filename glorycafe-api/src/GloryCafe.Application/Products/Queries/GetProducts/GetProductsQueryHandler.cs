using GloryCafe.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Products.Queries.GetProducts;

public class GetProductsQueryHandler
    : IRequestHandler<GetProductsQuery, IReadOnlyList<ProductDto>>
{
    private readonly IApplicationDbContext _db;
    private readonly IImageUrlBuilder _imageUrls;

    public GetProductsQueryHandler(IApplicationDbContext db, IImageUrlBuilder imageUrls)
    {
        _db = db;
        _imageUrls = imageUrls;
    }

    public async Task<IReadOnlyList<ProductDto>> Handle(
        GetProductsQuery request,
        CancellationToken cancellationToken)
    {
        // Captured so the concatenation translates to SQL rather than
        // forcing the rows into memory to call a method per product.
        var baseUrl = _imageUrls.PublicBaseUrl;

        var query = _db.Products.AsNoTracking();

        if (request.CategoryId is int categoryId)
            query = query.Where(p => p.CategoryId == categoryId);

        return await query
            .OrderBy(p => p.Category.DisplayOrder)
            .ThenBy(p => p.Name)
            .Select(p => new ProductDto(
                p.Id,
                p.Name,
                p.Description,
                p.Price,
                p.ImageStorageKey == null ? null : baseUrl + "/" + p.ImageStorageKey,
                p.IsAvailable,
                p.CategoryId,
                p.Category.Name))
            .ToListAsync(cancellationToken);
    }
}
