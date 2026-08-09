using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using GloryCafe.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.ApiTests.Products;

/// <summary>
/// The image URL a browser receives, asserted end to end.
///
/// This is the coverage whose absence let product images stay broken:
/// the API returned "/uploads/products/x.jpg", an origin-relative path,
/// and the frontend renders it with no base — so the browser asked the
/// frontend's own origin for it and got a 404 every time. Nothing on the
/// backend looked wrong, because from the backend's point of view nothing
/// was. Only a test that asserts what the client can actually fetch
/// catches it.
/// </summary>
public class ProductImageUrlTests : ApiTestBase
{
    public ProductImageUrlTests(GloryCafeApiFixture fixture) : base(fixture) { }

    private const string StorageKey = "products/aaaaaaaabbbbccccddddeeeeffff0000.jpg";

    private async Task<int> CreateProductAsync(string? storageKey)
    {
        var categoryId = await QueryAsync(db =>
            db.Categories.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync());

        var product = new Product
        {
            Name = $"Image fixture {Guid.NewGuid():N}",
            Description = "Created by ProductImageUrlTests.",
            Price = 4.50m,
            CategoryId = categoryId,
            IsAvailable = true,
            ImageStorageKey = storageKey,
        };

        await WriteAsync(db => { db.Products.Add(product); return Task.CompletedTask; });

        return product.Id;
    }

    [Fact]
    public async Task The_listed_image_url_is_absolute_and_fetchable_by_a_browser()
    {
        var productId = await CreateProductAsync(StorageKey);
        using var client = CreateClient();

        var products = await client.GetFromJsonAsync<List<ProductResponse>>("/api/products", Json);
        var imageUrl = products!.Single(p => p.Id == productId).ImageUrl;

        Assert.NotNull(imageUrl);

        // The whole point: a URL the browser can resolve without knowing
        // which origin served the page it appears on.
        Assert.True(
            Uri.TryCreate(imageUrl, UriKind.Absolute, out var parsed),
            $"Image URL \"{imageUrl}\" is not absolute — it would resolve against the frontend.");

        Assert.Contains(parsed!.Scheme, new[] { "http", "https" });
        Assert.EndsWith(StorageKey, imageUrl);
    }

    [Fact]
    public async Task A_single_product_reports_the_same_url_as_the_list()
    {
        var productId = await CreateProductAsync(StorageKey);
        using var client = CreateClient();

        var fromList = (await client.GetFromJsonAsync<List<ProductResponse>>("/api/products", Json))!
            .Single(p => p.Id == productId).ImageUrl;
        var fromDetail = (await client.GetFromJsonAsync<ProductResponse>($"/api/products/{productId}", Json))!
            .ImageUrl;

        Assert.Equal(fromList, fromDetail);
    }

    /// <summary>
    /// Null in, null out. Composing a bare base URL for an imageless
    /// product would render a broken-image icon on every such card.
    /// </summary>
    [Fact]
    public async Task A_product_without_an_image_reports_no_url()
    {
        var productId = await CreateProductAsync(null);
        using var client = CreateClient();

        var product = await client.GetFromJsonAsync<ProductResponse>($"/api/products/{productId}", Json);

        Assert.Null(product!.ImageUrl);
    }

    /// <summary>
    /// The key never leaves the database. What the client sees is a URL,
    /// and the raw JSON is checked so a future DTO field cannot leak the
    /// storage layout past a typed assertion.
    /// </summary>
    [Fact]
    public async Task The_raw_storage_key_is_not_exposed_on_its_own()
    {
        var productId = await CreateProductAsync(StorageKey);
        using var client = CreateClient();

        var json = await client.GetStringAsync($"/api/products/{productId}");

        Assert.DoesNotContain("storageKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain($"\"{StorageKey}\"", json);
    }

    /// <summary>
    /// S7's CORP half. Product images are fetched by a page served from
    /// another origin, so same-origin on these responses means the browser
    /// discards a perfectly good 200 and the photo never appears.
    /// </summary>
    [Fact]
    public async Task Upload_responses_are_readable_across_origins()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/uploads/products/does-not-exist.jpg");

        // 404 is expected and irrelevant; the header is what is under test,
        // and it is applied to every response under the prefix.
        Assert.Equal("cross-origin", Single(response, "Cross-Origin-Resource-Policy"));
    }

    [Fact]
    public async Task Api_responses_remain_locked_to_the_same_origin()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/products");

        await AssertStatusAsync(HttpStatusCode.OK, response);
        Assert.Equal("same-origin", Single(response, "Cross-Origin-Resource-Policy"));
    }

    /// <summary>
    /// The whole loop: upload through the real admin endpoint, then fetch
    /// the URL that came back. Everything else here asserts the shape of a
    /// string; this asserts that the string actually resolves to the
    /// bytes that were stored.
    ///
    /// The origin is configuration, and the test host is not listening on
    /// it, so the request is issued against the path — which is the part
    /// this application is responsible for serving.
    /// </summary>
    [Fact]
    public async Task An_uploaded_image_can_be_fetched_back_from_the_url_it_returned()
    {
        var productId = await CreateProductAsync(null);
        using var client = CreateClient();
        await AuthorizeAsAdminAsync(client);

        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Png(64, 64));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", "flat-white.png");

        var upload = await client.PostAsync($"/api/admin/products/{productId}/image", content);
        await AssertStatusAsync(HttpStatusCode.OK, upload);

        var imageUrl = (await upload.Content.ReadFromJsonAsync<UploadResponse>(Json))!.ImageUrl;
        Assert.True(Uri.TryCreate(imageUrl, UriKind.Absolute, out var parsed));

        var fetched = await client.GetAsync(parsed!.AbsolutePath);

        await AssertStatusAsync(HttpStatusCode.OK, fetched);
        Assert.Equal("cross-origin", Single(fetched, "Cross-Origin-Resource-Policy"));
        Assert.NotEmpty(await fetched.Content.ReadAsByteArrayAsync());

        // And the product now reports that same URL to the public menu.
        var product = await client.GetFromJsonAsync<ProductResponse>($"/api/products/{productId}", Json);
        Assert.Equal(imageUrl, product!.ImageUrl);
    }

    /// <summary>
    /// Writes and reads must resolve to the same directory even when the
    /// web root is not the default. They used to be derived independently
    /// — storage from WebRootPath, static files from
    /// ContentRootPath/wwwroot — which is identical until someone moves
    /// the web root, and then images are saved in one place and served
    /// from another. Both directories exist, so nothing errors; the photo
    /// is simply never found.
    ///
    /// ASPNETCORE_WEBROOT rather than UseWebRoot: Program.cs reads the
    /// environment during its top-level statements, before
    /// WebApplicationFactory's host-builder callbacks are applied.
    /// </summary>
    [Fact]
    public async Task An_upload_is_served_back_even_when_the_web_root_is_relocated()
    {
        var productId = await CreateProductAsync(null);

        var relocatedRoot = Path.Combine(Path.GetTempPath(), $"glorycafe-webroot-{Guid.NewGuid():N}");
        Directory.CreateDirectory(relocatedRoot);

        var original = Environment.GetEnvironmentVariable("ASPNETCORE_WEBROOT");
        Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", relocatedRoot);

        var factory = new WebApplicationFactory<Program>();
        try
        {
            using var client = factory.CreateClient();
            await AuthorizeAsAdminAsync(client);

            using var content = new MultipartFormDataContent();
            var file = new ByteArrayContent(Png(48, 48));
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            content.Add(file, "file", "relocated.png");

            var upload = await client.PostAsync($"/api/admin/products/{productId}/image", content);
            await AssertStatusAsync(HttpStatusCode.OK, upload);

            var imageUrl = (await upload.Content.ReadFromJsonAsync<UploadResponse>(Json))!.ImageUrl;
            var path = new Uri(imageUrl).AbsolutePath;

            // The file really is under the relocated root. The request
            // path mirrors the layout on disk, so it maps over directly
            // once the leading slash is gone.
            var onDisk = Path.Combine(
                relocatedRoot,
                path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

            Assert.True(
                File.Exists(onDisk),
                $"Nothing was written at {onDisk} for {path}.");

            // ...and the app serves it from there rather than from the
            // default wwwroot it no longer uses.
            await AssertStatusAsync(HttpStatusCode.OK, await client.GetAsync(path));
        }
        finally
        {
            try { factory.Dispose(); } catch { /* ignored */ }
            Environment.SetEnvironmentVariable("ASPNETCORE_WEBROOT", original);
            try { Directory.Delete(relocatedRoot, recursive: true); } catch { /* ignored */ }
        }
    }

    /// <summary>An admin that does not need to rotate its password first.</summary>
    private async Task AuthorizeAsAdminAsync(HttpClient client)
    {
        var email = $"images-{Guid.NewGuid():N}@apitests.local";
        const string password = "Image-Upload-Pass-1";

        var hasher = GetService<Application.Common.Interfaces.IPasswordHasher>();

        await WriteAsync(db =>
        {
            db.AdminUsers.Add(new Domain.Entities.AdminUser
            {
                Email = email,
                DisplayName = "Image Test Admin",
                PasswordHash = hasher.Hash(password),
                MustChangePassword = false,
                CreatedAt = DateTime.UtcNow,
            });
            return Task.CompletedTask;
        });

        var session = await LoginAsync(client, email, password);
        Authorize(client, session.AccessToken);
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

    private record UploadResponse(string ImageUrl);

    private static string Single(HttpResponseMessage response, string header)
    {
        Assert.True(
            response.Headers.TryGetValues(header, out var values),
            $"{header} is missing from a {(int)response.StatusCode} response.");

        return Assert.Single(values!);
    }

    private record ProductResponse(int Id, string Name, string? ImageUrl);
}
