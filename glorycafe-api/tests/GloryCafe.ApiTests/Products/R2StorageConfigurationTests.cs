using System.Net;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Interfaces;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Products;

/// <summary>
/// The app booted with object storage selected.
///
/// Every other test in this suite runs on local storage, so nothing
/// exercised the R2 branch of the pipeline — and the first time it ran, in
/// a container, the app did not start at all: passing a null public-asset
/// prefix to UseMiddleware left it with no constructor it could resolve.
/// A guard that only works in the configuration nobody deploys is not a
/// guard. (GC-007 · S7)
///
/// Placeholder credentials are enough: nothing contacts R2 during startup,
/// and these tests never upload.
/// </summary>
[Collection(ApiTestCollection.Name)]
public class R2StorageConfigurationTests
{
    private static readonly Dictionary<string, string?> R2Configuration = new()
    {
        ["Storage__Provider"] = "r2",
        ["Storage__PublicBaseUrl"] = "https://pub-testbucket.r2.dev",
        ["Storage__R2__BucketName"] = "glorycafe-images-test",
        ["Storage__R2__ServiceUrl"] = "https://example.r2.cloudflarestorage.com",
        ["Storage__R2__AccessKeyId"] = "placeholder-key-id",
        ["Storage__R2__SecretAccessKey"] = "placeholder-secret",
    };

    private static async Task WithR2HostAsync(Func<WebApplicationFactory<Program>, Task> body)
    {
        var originals = R2Configuration.ToDictionary(
            entry => entry.Key,
            entry => Environment.GetEnvironmentVariable(entry.Key));

        foreach (var (key, value) in R2Configuration)
            Environment.SetEnvironmentVariable(key, value);

        var factory = new WebApplicationFactory<Program>();
        try
        {
            await body(factory);
        }
        finally
        {
            try { factory.Dispose(); } catch { /* ignored */ }
            foreach (var (key, value) in originals)
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    [Fact]
    public async Task The_app_starts_with_object_storage_selected()
    {
        await WithR2HostAsync(async factory =>
        {
            using var client = factory.CreateClient();

            var response = await client.GetAsync("/api/products");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        });
    }

    [Fact]
    public async Task Object_storage_backs_the_file_storage_abstraction()
    {
        await WithR2HostAsync(factory =>
        {
            using var scope = factory.Services.CreateScope();
            var storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();

            Assert.Equal("R2FileStorage", storage.GetType().Name);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// With the bucket serving its own objects this app handles no image
    /// requests, so the static-file pipeline is gone and with it the CORP
    /// relaxation that only existed to support it. A cross-origin opening
    /// with nothing behind it is just an opening.
    /// </summary>
    [Fact]
    public async Task No_assets_are_served_from_this_origin()
    {
        await WithR2HostAsync(async factory =>
        {
            using var client = factory.CreateClient();

            var response = await client.GetAsync("/uploads/products/anything.jpg");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal(
                "same-origin",
                Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
        });
    }

    [Fact]
    public async Task The_composed_image_url_points_at_the_bucket()
    {
        await WithR2HostAsync(factory =>
        {
            using var scope = factory.Services.CreateScope();
            var urls = scope.ServiceProvider.GetRequiredService<IImageUrlBuilder>();

            Assert.Equal(
                "https://pub-testbucket.r2.dev/products/abc.jpg",
                urls.ToPublicUrl("products/abc.jpg"));

            Assert.Null(urls.ToPublicUrl(null));
            return Task.CompletedTask;
        });
    }
}
