using GloryCafe.API.Infrastructure;
using GloryCafe.Application.Admin.Products.Commands.CreateProduct;
using GloryCafe.Application.Admin.Products.Commands.DeleteProduct;
using GloryCafe.Application.Admin.Products.Commands.SetProductAvailability;
using GloryCafe.Application.Admin.Products.Commands.SetProductImage;
using GloryCafe.Application.Admin.Products.Commands.UpdateProduct;
using GloryCafe.Application.Admin.Products.Queries.GetAdminProducts;
using GloryCafe.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace GloryCafe.API.Controllers.Admin;

[Route("api/admin/products")]
public class ProductsAdminController : AdminControllerBase
{
    private readonly IFileStorage _fileStorage;
    private readonly IImageUrlBuilder _imageUrls;

    public ProductsAdminController(IFileStorage fileStorage, IImageUrlBuilder imageUrls)
    {
        _fileStorage = fileStorage;
        _imageUrls = imageUrls;
    }

    /// <summary>
    /// The catalogue as the panel needs it, carrying the concurrency token
    /// the storefront has no business seeing.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AdminProductDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<AdminProductDto>>> GetAll(CancellationToken cancellationToken)
        => Ok(await Mediator.Send(new GetAdminProductsQuery(), cancellationToken));

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create([FromBody] CreateProductCommand command, CancellationToken cancellationToken)
    {
        var id = await Mediator.Send(command, cancellationToken);
        return Created($"/api/products/{id}", new { id });
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var command = new UpdateProductCommand(
            id,
            request.Name,
            request.Description,
            request.Price,
            request.CategoryId,
            request.IsAvailable,
            request.Version);
        await Mediator.Send(command, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// The switch on the product list. One field, and no version: last
    /// press wins, which is the right answer for a switch and the wrong
    /// one for an edit form. See SetProductAvailabilityCommand.
    /// </summary>
    [HttpPatch("{id:int}/availability")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetAvailability(
        int id,
        [FromBody] SetAvailabilityRequest request,
        CancellationToken cancellationToken)
    {
        var isAvailable = await Mediator.Send(
            new SetProductAvailabilityCommand(id, request.IsAvailable), cancellationToken);

        return Ok(new { isAvailable });
    }

    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await Mediator.Send(new DeleteProductCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:int}/image")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ImageUploadValidator.MaxBytes)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadImage(int id, IFormFile file, CancellationToken cancellationToken)
    {
        var (ok, error, extension) = ImageUploadValidator.Validate(file);
        if (!ok)
            return ValidationProblem(error!);

        await using var stream = file.OpenReadStream();
        var storageKey = await _fileStorage.SaveAsync(stream, extension!, "products", cancellationToken);

        uint version;
        try
        {
            version = await Mediator.Send(new SetProductImageCommand(id, storageKey), cancellationToken);
        }
        catch
        {
            // The object is written but no row points at it. Remove it, or
            // it is orphaned in storage with nothing left to find it by.
            await _fileStorage.DeleteAsync(storageKey, cancellationToken);
            throw;
        }

        // The key is what was stored; the URL is what the browser needs. The
        // version goes back too: this write moved the row, and the form
        // that made it must not be refused for its own change.
        return Ok(new { imageUrl = _imageUrls.ToPublicUrl(storageKey), version });
    }

    /// <summary>
    /// Answers 200 with a body rather than 204, for the same reason the
    /// upload does: removing the photo moves the product's row version, and
    /// the form that removed it needs the new one to go on saving.
    /// </summary>
    [HttpDelete("{id:int}/image")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteImage(int id, CancellationToken cancellationToken)
    {
        var version = await Mediator.Send(new SetProductImageCommand(id, null), cancellationToken);
        return Ok(new { imageUrl = (string?)null, version });
    }

    private ActionResult ValidationProblem(string detail)
    {
        return BadRequest(new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["File"] = new[] { detail }
        }));
    }
}

public record UpdateProductRequest(
    string Name,
    string Description,
    decimal Price,
    int CategoryId,
    bool IsAvailable,
    uint Version);

public record SetAvailabilityRequest(bool IsAvailable);
