using System.Buffers.Binary;

namespace GloryCafe.API.Infrastructure;

/// <summary>
/// Decides whether an uploaded file may be written to storage, and under
/// what extension.
///
/// The extension is derived from the file's OWN BYTES, never from the
/// client-declared Content-Type. Previously the declared type chose both
/// the allow-list entry and the stored extension, so an attacker picked
/// the name their bytes would be served under. (GC-007 · S6)
/// </summary>
public static class ImageUploadValidator
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>
    /// Guards against decompression bombs: a 40-byte PNG header can
    /// declare 60000x60000, and anything that later re-encodes or
    /// thumbnails it would allocate gigabytes.
    /// </summary>
    public const int MaxDimension = 8000;

    /// <summary>Enough for any header this validator reads.</summary>
    private const int HeaderBytes = 32;

    public static (bool ok, string? error, string? extension) Validate(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return (false, "Image file is required.", null);

        if (file.Length > MaxBytes)
            return (false, $"Image exceeds maximum size of {MaxBytes / (1024 * 1024)} MB.", null);

        var header = ReadHeader(file);
        if (header.Length < 12)
            return (false, "Image content could not be read.", null);

        var format = Detect(header);
        if (format is null)
            return (false, "Image must be JPEG, PNG, or WebP.", null);

        var dimensions = ReadDimensions(header, format.Value);
        if (dimensions is { } size && !IsWithinDimensionLimits(size))
        {
            return (
                false,
                $"Image dimensions must be between 1x1 and {MaxDimension}x{MaxDimension} pixels.",
                null);
        }

        return (true, null, ExtensionFor(format.Value));
    }

    private enum ImageFormat
    {
        Jpeg,
        Png,
        WebP,
    }

    private static byte[] ReadHeader(IFormFile file)
    {
        using var stream = file.OpenReadStream();
        var buffer = new byte[HeaderBytes];

        var total = 0;
        while (total < buffer.Length)
        {
            var read = stream.Read(buffer, total, buffer.Length - total);
            if (read == 0)
                break;
            total += read;
        }

        return total == buffer.Length ? buffer : buffer[..total];
    }

    private static ImageFormat? Detect(ReadOnlySpan<byte> header)
    {
        if (StartsWith(header, [0xFF, 0xD8, 0xFF]))
            return ImageFormat.Jpeg;

        if (StartsWith(header, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return ImageFormat.Png;

        // A RIFF container alone is not a WebP — AVI and WAV are RIFF too.
        // The format lives in the FourCC at offset 8, which the previous
        // check never looked at, so any RIFF file passed as .webp.
        if (StartsWith(header, [0x52, 0x49, 0x46, 0x46]) &&
            header.Length >= 12 &&
            header[8] == 0x57 && header[9] == 0x45 &&
            header[10] == 0x42 && header[11] == 0x50)
        {
            return ImageFormat.WebP;
        }

        return null;
    }

    private static string ExtensionFor(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => ".jpg",
        ImageFormat.Png => ".png",
        ImageFormat.WebP => ".webp",
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    /// <summary>
    /// Both bounds are checked, and the values are unsigned.
    ///
    /// Reading them as <c>int</c> was exploitable: a PNG declaring
    /// 0xFFFFFFFF came back as -1, and an upper-bound-only check let it
    /// straight through — the most hostile value in the field was the one
    /// that passed. Zero is rejected too: it is invalid in both formats
    /// and would divide by zero in anything that scales the image.
    /// </summary>
    private static bool IsWithinDimensionLimits((uint Width, uint Height) size) =>
        size.Width is > 0 and <= MaxDimension &&
        size.Height is > 0 and <= MaxDimension;

    /// <summary>
    /// Reads dimensions where the header makes it cheap and unambiguous.
    /// Returns null when they cannot be determined from these bytes — a
    /// progressive JPEG, or a WebP in a variant whose size sits deeper in
    /// the file. That is a size check we skip, not an upload we accept
    /// blindly: MaxBytes still applies.
    /// </summary>
    private static (uint Width, uint Height)? ReadDimensions(
        ReadOnlySpan<byte> header,
        ImageFormat format)
    {
        switch (format)
        {
            case ImageFormat.Png when header.Length >= 24:
                // IHDR is always the first chunk: width and height are
                // big-endian UNSIGNED 32-bit at offsets 16 and 20.
                return (
                    BinaryPrimitives.ReadUInt32BigEndian(header[16..20]),
                    BinaryPrimitives.ReadUInt32BigEndian(header[20..24]));

            case ImageFormat.WebP when header.Length >= 30 && IsLossyWebP(header):
                // VP8 keyframe: 14-bit width and height, little-endian,
                // at offsets 26 and 28. The mask bounds these to 0..16383,
                // so they cannot overflow — but they can still be zero.
                return (
                    (uint)(BinaryPrimitives.ReadUInt16LittleEndian(header[26..28]) & 0x3FFF),
                    (uint)(BinaryPrimitives.ReadUInt16LittleEndian(header[28..30]) & 0x3FFF));

            default:
                return null;
        }
    }

    private static bool IsLossyWebP(ReadOnlySpan<byte> header) =>
        header.Length >= 16 &&
        header[12] == 0x56 && header[13] == 0x50 &&
        header[14] == 0x38 && header[15] == 0x20;

    private static bool StartsWith(ReadOnlySpan<byte> header, ReadOnlySpan<byte> signature) =>
        header.Length >= signature.Length && header[..signature.Length].SequenceEqual(signature);
}
