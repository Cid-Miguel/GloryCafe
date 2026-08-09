using FluentValidation.TestHelper;
using GloryCafe.Application.Admin.Products.Commands.SetProductImage;

namespace GloryCafe.Tests.Application.Products;

/// <summary>
/// The image field is stored and later rendered into an <c>&lt;img src&gt;</c>,
/// so what may be written into it is worth stating precisely. It accepts a
/// storage key and nothing else.
/// </summary>
public class SetProductImageCommandValidatorTests
{
    private readonly SetProductImageCommandValidator _validator = new();

    private TestValidationResult<SetProductImageCommand> Validate(string? storageKey) =>
        _validator.TestValidate(new SetProductImageCommand(1, storageKey));

    [Fact]
    public void Accepts_a_key_of_the_shape_the_storage_produces()
    {
        Validate("products/4f3ad0e2b1c94d7f8a6e5b3c2d1f0a9e.jpg")
            .ShouldNotHaveValidationErrorFor(x => x.StorageKey);
    }

    [Fact]
    public void Accepts_null_because_that_clears_the_image()
    {
        Validate(null).ShouldNotHaveValidationErrorFor(x => x.StorageKey);
    }

    /// <summary>
    /// An absolute URL is the one that matters: it would let an admin point
    /// a product image at any host on the internet, and the value is
    /// rendered straight into the customer-facing menu.
    /// </summary>
    [Theory]
    [InlineData("https://evil.example.com/pwn.jpg")]
    [InlineData("http://evil.example.com/pwn.jpg")]
    [InlineData("//evil.example.com/pwn.jpg")]
    [InlineData("data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=")]
    [InlineData("javascript:alert(1)")]
    public void Rejects_anything_that_addresses_another_origin(string storageKey)
    {
        Validate(storageKey).ShouldHaveValidationErrorFor(x => x.StorageKey);
    }

    [Theory]
    [InlineData("products/../../etc/passwd")]
    [InlineData("../products/x.jpg")]
    [InlineData("products/..%2fx.jpg")]
    [InlineData("products\\x.jpg")]
    public void Rejects_traversal_and_foreign_separators(string storageKey)
    {
        Validate(storageKey).ShouldHaveValidationErrorFor(x => x.StorageKey);
    }

    [Theory]
    [InlineData("/uploads/products/x.jpg")]  // the pre-2C-1 format
    [InlineData("products/x.jpg/extra")]     // more than one segment
    [InlineData("products")]                 // no file
    [InlineData("x.jpg")]                    // no folder
    [InlineData("")]
    public void Rejects_anything_that_is_not_exactly_folder_slash_file(string storageKey)
    {
        Validate(storageKey).ShouldHaveValidationErrorFor(x => x.StorageKey);
    }
}
