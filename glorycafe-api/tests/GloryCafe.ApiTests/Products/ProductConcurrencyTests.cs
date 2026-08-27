using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GloryCafe.ApiTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.ApiTests.Products;

/// <summary>
/// C2: two people editing the catalogue could silently overwrite each
/// other, and the availability switch was the likeliest way it happened —
/// it sent the whole row back to change one boolean.
/// </summary>
public class ProductConcurrencyTests : ApiTestBase
{
    public ProductConcurrencyTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task The_admin_catalogue_hands_out_a_version()
    {
        using var admin = await CreateAdminClientAsync();

        var product = await FirstAdminProductAsync(admin);

        Assert.NotEqual(0u, product.Version);
    }

    /// <summary>
    /// The storefront has no business receiving it, and asserting on the
    /// raw JSON catches a field added to the public DTO later.
    /// </summary>
    [Fact]
    public async Task The_public_catalogue_does_not()
    {
        using var client = CreateClient();

        var raw = await client.GetStringAsync("/api/products");

        using var document = JsonDocument.Parse(raw);
        var first = document.RootElement.EnumerateArray().First();

        Assert.False(first.TryGetProperty("version", out _));
    }

    [Fact]
    public async Task A_save_built_on_the_current_version_succeeds()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        var response = await SaveAsync(admin, product, name: "Renamed once", version: product.Version);

        await AssertStatusAsync(HttpStatusCode.NoContent, response);
    }

    /// <summary>
    /// The whole point. Two editors open the same product; the second save
    /// must be refused rather than reverting the first.
    /// </summary>
    [Fact]
    public async Task A_save_built_on_a_version_someone_else_replaced_is_refused()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        var staleVersion = product.Version;

        // Editor A saves.
        await AssertStatusAsync(
            HttpStatusCode.NoContent,
            await SaveAsync(admin, product, name: "Editor A won", version: staleVersion));

        // Editor B, still holding the version from before A's save.
        var response = await SaveAsync(admin, product, name: "Editor B", version: staleVersion);

        await AssertStatusAsync(HttpStatusCode.Conflict, response);

        // And A's work survived, which is the outcome that matters.
        var name = await QueryAsync(db => db.Products
            .Where(p => p.Id == product.Id)
            .Select(p => p.Name)
            .SingleAsync());

        Assert.Equal("Editor A won", name);
    }

    /// <summary>
    /// The message has to say what to do next. "Conflict" alone leaves
    /// someone pressing Save harder.
    /// </summary>
    [Fact]
    public async Task The_refusal_explains_itself()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        await SaveAsync(admin, product, name: "Moved on", version: product.Version);
        var response = await SaveAsync(admin, product, name: "Stale", version: product.Version);

        var body = await response.Content.ReadAsStringAsync();

        Assert.Contains("Someone else changed this", body);
        Assert.Contains("Reload", body);
    }

    /// <summary>
    /// The defect C2 actually describes. The switch used to PUT the whole
    /// row from whatever the browser had cached, so toggling availability
    /// reverted any field edited since that page loaded.
    ///
    /// Reverting the handler to a full update turns this red.
    /// </summary>
    [Fact]
    public async Task Toggling_availability_leaves_every_other_field_alone()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        // Somebody renames it and changes the price after the list loaded.
        await AssertStatusAsync(
            HttpStatusCode.NoContent,
            await SaveAsync(admin, product, name: "Renamed after load", version: product.Version, price: 9.75m));

        // The switch is pressed from the stale list.
        var toggle = await admin.PatchAsJsonAsync(
            $"/api/admin/products/{product.Id}/availability",
            new { isAvailable = !product.IsAvailable },
            Json);

        await AssertStatusAsync(HttpStatusCode.OK, toggle);

        var saved = await QueryAsync(db => db.Products
            .Where(p => p.Id == product.Id)
            .Select(p => new { p.Name, p.Price, p.IsAvailable })
            .SingleAsync());

        Assert.Equal("Renamed after load", saved.Name);
        Assert.Equal(9.75m, saved.Price);
        Assert.Equal(!product.IsAvailable, saved.IsAvailable);
    }

    /// <summary>
    /// And the switch must not demand a version: refusing a toggle because
    /// somebody edited the description would make the fastest control in
    /// the panel the most likely to fail.
    /// </summary>
    [Fact]
    public async Task Toggling_availability_needs_no_version_at_all()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        await SaveAsync(admin, product, name: "Changed underneath", version: product.Version);

        var toggle = await admin.PatchAsJsonAsync(
            $"/api/admin/products/{product.Id}/availability",
            new { isAvailable = false },
            Json);

        await AssertStatusAsync(HttpStatusCode.OK, toggle);
    }

    /// <summary>
    /// A 409 the editor caused themselves.
    ///
    /// The image lives on the product row, so uploading one bumps xmin.
    /// The open form is still holding the version it captured when it
    /// opened, so the perfectly ordinary sequence — open a product, add a
    /// photo, fix the price, save — was refused with "someone else changed
    /// this product", naming the person doing it.
    ///
    /// Optimistic concurrency has to be about what OTHER people did. A
    /// change this session made is a change this session knows about.
    /// </summary>
    [Fact]
    public async Task Uploading_an_image_does_not_invalidate_the_form_that_uploaded_it()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        var versionAtOpen = product.Version;

        var upload = await UploadImageAsync(admin, product.Id);
        await AssertStatusAsync(HttpStatusCode.OK, upload);

        var afterUpload = (await upload.Content.ReadFromJsonAsync<UploadResponse>(Json))!;

        // The upload hands back the version it produced, so the form can
        // keep saving against a version it is responsible for.
        Assert.NotEqual(versionAtOpen, afterUpload.Version);

        var save = await SaveAsync(admin, product, name: "Photo then price", version: afterUpload.Version);

        await AssertStatusAsync(HttpStatusCode.NoContent, save);
    }

    /// <summary>Same story for removing a photo.</summary>
    [Fact]
    public async Task Deleting_an_image_does_not_invalidate_the_form_that_deleted_it()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        await AssertStatusAsync(HttpStatusCode.OK, await UploadImageAsync(admin, product.Id));

        var removal = await admin.DeleteAsync($"/api/admin/products/{product.Id}/image");
        await AssertStatusAsync(HttpStatusCode.OK, removal);

        var afterRemoval = (await removal.Content.ReadFromJsonAsync<UploadResponse>(Json))!;

        var save = await SaveAsync(admin, product, name: "Removed then renamed", version: afterRemoval.Version);

        await AssertStatusAsync(HttpStatusCode.NoContent, save);
    }

    /// <summary>
    /// And the guarantee that matters has to survive all of it: someone
    /// ELSE's change still wins a conflict, even across an image upload.
    /// </summary>
    [Fact]
    public async Task Another_editor_still_wins_after_an_image_upload()
    {
        using var admin = await CreateAdminClientAsync();
        var product = await FirstAdminProductAsync(admin);

        var upload = await UploadImageAsync(admin, product.Id);
        var mine = (await upload.Content.ReadFromJsonAsync<UploadResponse>(Json))!.Version;

        // Somebody else saves in between, moving the row past my version.
        await AssertStatusAsync(
            HttpStatusCode.NoContent,
            await SaveAsync(admin, product, name: "Editor A", version: mine));

        var save = await SaveAsync(admin, product, name: "Editor B", version: mine);

        await AssertStatusAsync(HttpStatusCode.Conflict, save);
    }

    [Fact]
    public async Task Toggling_an_unknown_product_is_not_found()
    {
        using var admin = await CreateAdminClientAsync();

        var response = await admin.PatchAsJsonAsync(
            "/api/admin/products/999999/availability",
            new { isAvailable = false },
            Json);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_admin_catalogue_requires_authentication()
    {
        using var anonymous = CreateClient();

        var response = await anonymous.GetAsync("/api/admin/products");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<AdminProduct> FirstAdminProductAsync(HttpClient admin)
    {
        var products = await admin.GetFromJsonAsync<List<AdminProduct>>("/api/admin/products", Json);
        return products!.First();
    }

    private Task<HttpResponseMessage> SaveAsync(
        HttpClient admin,
        AdminProduct product,
        string name,
        uint version,
        decimal? price = null) =>
        admin.PutAsJsonAsync(
            $"/api/admin/products/{product.Id}",
            new
            {
                name,
                description = product.Description,
                price = price ?? product.Price,
                categoryId = product.CategoryId,
                isAvailable = product.IsAvailable,
                version,
            },
            Json);

    private async Task<HttpResponseMessage> UploadImageAsync(HttpClient admin, int productId)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Png(64, 64));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", "concurrency.png");

        return await admin.PostAsync($"/api/admin/products/{productId}/image", content);
    }

    private static byte[] Png(uint width, uint height)
    {
        var bytes = new byte[32];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }

    private record UploadResponse(string? ImageUrl, uint Version);

    private record AdminProduct(
        int Id,
        string Name,
        string Description,
        decimal Price,
        string? ImageUrl,
        bool IsAvailable,
        int CategoryId,
        string CategoryName,
        uint Version);
}
