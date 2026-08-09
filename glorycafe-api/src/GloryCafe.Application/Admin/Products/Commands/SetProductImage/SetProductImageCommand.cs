using MediatR;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductImage;

/// <summary>A null key clears the image. Otherwise a storage key, never a URL.</summary>
public record SetProductImageCommand(int ProductId, string? StorageKey) : IRequest;
