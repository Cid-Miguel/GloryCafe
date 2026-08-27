using GloryCafe.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Application.Admin.Products.Queries.GetAdminProducts;

public class GetAdminProductsQueryHandler
    : IRequestHandler<GetAdminProductsQuery, IReadOnlyList<AdminProductDto>>
{
    private readonly IApplicationDbContext _db;
    private readonly IImageUrlBuilder _imageUrls;

    public GetAdminProductsQueryHandler(IApplicationDbContext db, IImageUrlBuilder imageUrls)
    {
        _db = db;
        _imageUrls = imageUrls;
    }

    public async Task<IReadOnlyList<AdminProductDto>> Handle(
        GetAdminProductsQuery request,
        CancellationToken cancellationToken)
    {
        var rows = await _db.Products
            .AsNoTracking()
            .OrderBy(p => p.Category.Name)
            .ThenBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Description,
                p.Price,
                p.ImageStorageKey,
                p.IsAvailable,
                p.CategoryId,
                CategoryName = p.Category.Name,
                p.Version,
            })
            .ToListAsync(cancellationToken);

        // The public origin is composed on the way out, never stored, so
        // moving images behind another domain stays one configuration
        // change.
        return rows
            .Select(p => new AdminProductDto(
                p.Id,
                p.Name,
                p.Description,
                p.Price,
                _imageUrls.ToPublicUrl(p.ImageStorageKey),
                p.IsAvailable,
                p.CategoryId,
                p.CategoryName,
                p.Version))
            .ToList();
    }
}
