using MediatR;

namespace GloryCafe.Application.Admin.Products.Commands.UpdateProduct;

/// <param name="Version">
/// The row version the editor last read (PostgreSQL's xmin, handed out by
/// the admin products query). The save is refused if the row has moved on
/// since. (GC-007 · C2)
/// </param>
public record UpdateProductCommand(
    int Id,
    string Name,
    string Description,
    decimal Price,
    int CategoryId,
    bool IsAvailable,
    uint Version) : IRequest;
