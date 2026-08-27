using MediatR;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductImage;

/// <summary>A null key clears the image. Otherwise a storage key, never a URL.</summary>
/// <returns>
/// The product's row version AFTER the change.
///
/// The image lives on the product row, so setting it moves <c>xmin</c> —
/// which invalidates the version the open edit form is holding. Handing
/// the new one back is what stops a form giving its own user a 409 for
/// adding a photo and then saving a price. (GC-007 · C2)
/// </returns>
public record SetProductImageCommand(int ProductId, string? StorageKey) : IRequest<uint>;
