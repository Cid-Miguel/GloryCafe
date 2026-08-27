using MediatR;

namespace GloryCafe.Application.Admin.Products.Queries.GetAdminProducts;

/// <summary>
/// The catalogue as the panel needs it.
///
/// Separate from the public <c>GetProducts</c> for two reasons. The panel
/// needs the concurrency token and the storefront has no business seeing
/// it; and while the two shared one query, the public endpoint could never
/// start filtering unavailable products (C4) without blinding the panel to
/// exactly the rows it exists to manage.
/// </summary>
public record GetAdminProductsQuery : IRequest<IReadOnlyList<AdminProductDto>>;

public record AdminProductDto(
    int Id,
    string Name,
    string Description,
    decimal Price,
    string? ImageUrl,
    bool IsAvailable,
    int CategoryId,
    string CategoryName,
    /// <summary>
    /// PostgreSQL's xmin for this row. Sent back on update so the server
    /// can refuse a save built on a version somebody else has replaced.
    /// </summary>
    uint Version);
