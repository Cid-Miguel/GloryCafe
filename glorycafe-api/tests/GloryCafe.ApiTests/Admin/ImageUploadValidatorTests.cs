using GloryCafe.API.Infrastructure;
using Microsoft.AspNetCore.Http;

namespace GloryCafe.ApiTests.Admin;

/// <summary>
/// S6. The validator decides what bytes get written to storage and under
/// what name, so its job is to disbelieve everything the client says.
///
/// Lives in ApiTests because the type is in the API project; it needs no
/// host, so it deliberately does not use the fixture.
/// </summary>
public class ImageUploadValidatorTests
{
    [Fact]
    public void Accepts_a_real_png_and_names_it_from_its_bytes()
    {
        var (ok, error, extension) = ImageUploadValidator.Validate(
            File(Png(width: 100, height: 100), contentType: "image/png"));

        Assert.True(ok, error);
        Assert.Equal(".png", extension);
    }

    [Fact]
    public void Accepts_a_real_jpeg()
    {
        var (ok, _, extension) = ImageUploadValidator.Validate(
            File([0xFF, 0xD8, 0xFF, 0xE0, .. new byte[28]], "image/jpeg"));

        Assert.True(ok);
        Assert.Equal(".jpg", extension);
    }

    [Fact]
    public void Accepts_a_real_webp()
    {
        var (ok, _, extension) = ImageUploadValidator.Validate(
            File(WebP(width: 100, height: 100), "image/webp"));

        Assert.True(ok);
        Assert.Equal(".webp", extension);
    }

    /// <summary>
    /// The bug this fix exists for: the old check compared only "RIFF" at
    /// bytes 0-3 and never looked at the FourCC at offset 8, so an AVI or
    /// WAV was stored as .webp.
    /// </summary>
    [Theory]
    [InlineData("AVI ")]
    [InlineData("WAVE")]
    public void Rejects_a_RIFF_container_that_is_not_a_webp(string fourCc)
    {
        var bytes = new byte[32];
        "RIFF"u8.CopyTo(bytes);
        System.Text.Encoding.ASCII.GetBytes(fourCc).CopyTo(bytes, 8);

        var (ok, error, _) = ImageUploadValidator.Validate(File(bytes, "image/webp"));

        Assert.False(ok);
        Assert.NotNull(error);
    }

    /// <summary>
    /// The extension must follow the bytes, not the declaration —
    /// otherwise the client chooses the name its content is served under.
    /// </summary>
    [Fact]
    public void Names_the_file_from_its_bytes_not_its_declared_content_type()
    {
        var (ok, _, extension) = ImageUploadValidator.Validate(
            File(Png(10, 10), contentType: "image/webp"));

        Assert.True(ok);
        Assert.Equal(".png", extension);
    }

    [Fact]
    public void Rejects_content_that_is_not_an_image_whatever_it_claims()
    {
        var (ok, _, _) = ImageUploadValidator.Validate(
            File("<?php system($_GET['c']); ?>"u8.ToArray(), "image/png"));

        Assert.False(ok);
    }

    [Fact]
    public void Rejects_an_svg_even_though_it_is_an_image()
    {
        var (ok, _, _) = ImageUploadValidator.Validate(
            File("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray(), "image/svg+xml"));

        Assert.False(ok);
    }

    [Fact]
    public void Rejects_an_empty_file()
    {
        var (ok, _, _) = ImageUploadValidator.Validate(File([], "image/png"));

        Assert.False(ok);
    }

    /// <summary>
    /// A tiny header can declare enormous dimensions; anything that later
    /// re-encodes or thumbnails it would allocate gigabytes.
    /// </summary>
    [Fact]
    public void Rejects_a_png_declaring_dimensions_beyond_the_cap()
    {
        var (ok, error, _) = ImageUploadValidator.Validate(
            File(Png(width: 60_000, height: 60_000), "image/png"));

        Assert.False(ok);
        Assert.Contains("dimensions", error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rejects_a_lossy_webp_declaring_dimensions_beyond_the_cap()
    {
        var (ok, _, _) = ImageUploadValidator.Validate(
            File(WebP(width: 16_000, height: 16_000), "image/webp"));

        Assert.False(ok);
    }

    [Fact]
    public void Accepts_a_png_exactly_at_the_dimension_cap()
    {
        var (ok, error, _) = ImageUploadValidator.Validate(
            File(Png(ImageUploadValidator.MaxDimension, ImageUploadValidator.MaxDimension), "image/png"));

        Assert.True(ok, error);
    }

    /// <summary>
    /// The dimension check used to read these as signed, so 0xFFFFFFFF
    /// arrived as -1 and sailed past an upper-bound-only comparison: the
    /// most hostile value in the field was the one that passed. Both
    /// bounds are checked now, on unsigned values.
    /// </summary>
    [Theory]
    [InlineData(0xFFFFFFFF)] // -1 when read as int
    [InlineData(0x80000000)] // int.MinValue when read as int
    [InlineData(0xFFFFFFF0)]
    public void Rejects_a_png_whose_dimensions_overflow_a_signed_read(uint declared)
    {
        var (ok, _, _) = ImageUploadValidator.Validate(
            File(PngRaw(width: declared, height: 100), "image/png"));

        Assert.False(ok);

        var (heightOk, _, _) = ImageUploadValidator.Validate(
            File(PngRaw(width: 100, height: declared), "image/png"));

        Assert.False(heightOk);
    }

    /// <summary>
    /// Zero is invalid in both formats and would divide by zero in
    /// anything that scales the image.
    /// </summary>
    [Theory]
    [InlineData(0u, 100u)]
    [InlineData(100u, 0u)]
    [InlineData(0u, 0u)]
    public void Rejects_a_png_with_a_zero_dimension(uint width, uint height)
    {
        var (ok, _, _) = ImageUploadValidator.Validate(
            File(PngRaw(width, height), "image/png"));

        Assert.False(ok);
    }

    [Fact]
    public void Rejects_a_webp_with_a_zero_dimension()
    {
        var (ok, _, _) = ImageUploadValidator.Validate(
            File(WebP(width: 0, height: 0), "image/webp"));

        Assert.False(ok);
    }

    // ── Fixtures ──────────────────────────────────────────────────────

    private static byte[] Png(int width, int height) =>
        PngRaw((uint)width, (uint)height);

    /// <summary>
    /// PNG signature + an IHDR chunk carrying the dimensions. Takes uint
    /// so a test can declare values no valid PNG would contain.
    /// </summary>
    private static byte[] PngRaw(uint width, uint height)
    {
        var bytes = new byte[32];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }

    /// <summary>RIFF/WEBP container holding a lossy VP8 keyframe header.</summary>
    private static byte[] WebP(int width, int height)
    {
        var bytes = new byte[32];
        "RIFF"u8.CopyTo(bytes);
        "WEBP"u8.CopyTo(bytes.AsSpan(8));
        "VP8 "u8.CopyTo(bytes.AsSpan(12));
        bytes[26] = (byte)(width & 0xFF);
        bytes[27] = (byte)((width >> 8) & 0x3F);
        bytes[28] = (byte)(height & 0xFF);
        bytes[29] = (byte)((height >> 8) & 0x3F);
        return bytes;
    }

    private static IFormFile File(byte[] content, string contentType) =>
        new FormFile(new MemoryStream(content), 0, content.Length, "file", "upload.bin")
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
}
