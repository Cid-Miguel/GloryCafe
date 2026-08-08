using System.Security.Cryptography;
using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.Infrastructure.Common;

public class PublicTokenGenerator : IPublicTokenGenerator
{
    // 16 bytes = 128 bits. This token is the ONLY thing standing between
    // a stranger and someone else's order, so it uses a cryptographic
    // RNG rather than Guid.NewGuid() — a v4 GUID would be fine in
    // practice, but "fine in practice" is not a property worth relying
    // on for an authorisation capability.
    private const int TokenBytes = 16;

    public string Generate()
    {
        Span<byte> buffer = stackalloc byte[TokenBytes];
        RandomNumberGenerator.Fill(buffer);

        // Base64Url: URL-safe with no padding, so the token drops
        // straight into /order/{token} without escaping.
        return Base64UrlEncode(buffer);
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
