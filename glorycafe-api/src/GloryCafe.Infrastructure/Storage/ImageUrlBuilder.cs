using GloryCafe.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace GloryCafe.Infrastructure.Storage;

public class ImageUrlBuilder : IImageUrlBuilder
{
    public ImageUrlBuilder(IOptions<StorageSettings> settings)
    {
        // Normalised once. A trailing slash in configuration would
        // otherwise produce "…/uploads//products/x.jpg", which most
        // servers tolerate and some do not.
        PublicBaseUrl = (settings.Value.PublicBaseUrl ?? string.Empty).TrimEnd('/');
    }

    public string PublicBaseUrl { get; }

    public string? ToPublicUrl(string? storageKey) =>
        string.IsNullOrWhiteSpace(storageKey)
            ? null
            : $"{PublicBaseUrl}/{storageKey}";
}
