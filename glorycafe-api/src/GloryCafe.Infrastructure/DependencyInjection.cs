using Amazon.Runtime;
using Amazon.S3;
using GloryCafe.Application.Common.Auth;
using GloryCafe.Application.Common.Email;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using GloryCafe.Infrastructure.Auth;
using GloryCafe.Infrastructure.Common;
using GloryCafe.Infrastructure.Email;
using GloryCafe.Infrastructure.Persistence;
using GloryCafe.Infrastructure.Persistence.Seeding;
using GloryCafe.Infrastructure.Shop;
using GloryCafe.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Connection string 'DefaultConnection' is missing. " +
                "In development, set it via `dotnet user-secrets set " +
                "\"ConnectionStrings:DefaultConnection\" \"...\"`. In " +
                "production, set the env var ConnectionStrings__DefaultConnection.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());

        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<AdminSeedSettings>(configuration.GetSection(AdminSeedSettings.SectionName));
        services.Configure<OpeningHoursSettings>(configuration.GetSection(OpeningHoursSettings.SectionName));
        services.Configure<LoginSecuritySettings>(configuration.GetSection(LoginSecuritySettings.SectionName));

        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPublicTokenGenerator, PublicTokenGenerator>();

        services.AddScoped<IOrderNumberAllocator, PostgresOrderNumberAllocator>();
        // Scoped, not singleton: it holds the request's DbContext.
        services.AddScoped<IShopAvailability, ShopAvailability>();
        services.AddScoped<DbInitializer>();

        AddEmailSender(services, configuration);

        return services;
    }

    /// <summary>
    /// Image storage and the public URLs that address it.
    /// <para>
    /// Separate from <see cref="AddInfrastructure"/> and taking a path,
    /// because the only sensible local root is the web root and that is an
    /// ASP.NET concept this project does not reference. The caller knows
    /// it; this layer does not need to.
    /// </para>
    /// </summary>
    public static StorageProvider AddStorage(
        this IServiceCollection services,
        IConfiguration configuration,
        string localRootPath,
        string environmentName)
    {
        var isDevelopment = environmentName == "Development";

        // Local storage needs a filesystem that outlives the process. A
        // developer's machine has one and so does the test host; every
        // environment this actually deploys to runs a container that does
        // not. Kept here rather than at the call site so the policy lives
        // with the layer that owns storage.
        var filesystemIsDurable = isDevelopment || environmentName == "Testing";

        services.Configure<StorageSettings>(configuration.GetSection(StorageSettings.SectionName));
        services.AddSingleton<IImageUrlBuilder, ImageUrlBuilder>();

        // Absolute, and checked here rather than trusted. A relative value
        // recreates the exact defect this indirection exists to fix:
        // "/uploads/x.jpg" in an <img src> resolves against whatever
        // origin served the page, which is the frontend, not the API — so
        // every product image 404s and nothing in the backend looks wrong.
        var publicBaseUrl = configuration.GetValue<string>("Storage:PublicBaseUrl");

        if (string.IsNullOrWhiteSpace(publicBaseUrl))
            throw new InvalidOperationException(
                "Storage:PublicBaseUrl is not configured. Set it to the absolute origin that " +
                "serves images, e.g. \"http://localhost:5089/uploads\" in development.");

        if (!Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException(
                $"Storage:PublicBaseUrl must be an absolute http(s) URL; got \"{publicBaseUrl}\". " +
                "A relative path here would be resolved against the frontend's origin rather " +
                "than this API's, and every product image would fail to load.");

        // appsettings.json ships a localhost default so a fresh clone runs
        // with no configuration at all. That default must never reach a
        // real deployment: an operator who forgets the environment variable
        // would get a healthy-looking app whose every product image points
        // at a machine only they can reach — broken photos, and nothing
        // logged anywhere to say why.
        //
        // The default stays where it is rather than moving to
        // appsettings.Development.json, because that file is gitignored:
        // moving it there would leave a fresh clone, and CI, unable to
        // start at all.
        if (!isDevelopment && parsed.IsLoopback)
            throw new InvalidOperationException(
                $"Storage:PublicBaseUrl is still the development default (\"{publicBaseUrl}\"). " +
                "A loopback address is unreachable from any browser but the server's own. " +
                "Set Storage__PublicBaseUrl to the public origin that serves images, e.g. " +
                "the R2 bucket domain.");

        var configured = configuration.GetValue<string>("Storage:Provider");
        var provider = configured?.Trim().ToLowerInvariant();

        switch (provider)
        {
            // Absent is intentional: a fresh clone stores images on disk
            // and runs with no cloud account.
            case null or "" or "local":
                // Every platform this deploys to has an ephemeral
                // filesystem. Local storage there does not fail — it works
                // perfectly until the next redeploy, and then every photo
                // the owner uploaded is gone, with the database still
                // pointing at all of them. Silent data loss on a timer.
                if (!filesystemIsDurable)
                    throw new InvalidOperationException(
                        "Storage:Provider is 'local', which stores images on the container's own " +
                        "filesystem. That filesystem does not survive a redeploy, so every uploaded " +
                        "image would be lost while the database kept referencing it. Set " +
                        "Storage__Provider to 'r2' outside Development.");

                Directory.CreateDirectory(localRootPath);
                services.AddSingleton<IFileStorage>(sp => new LocalFileStorage(
                    localRootPath,
                    sp.GetRequiredService<ILogger<LocalFileStorage>>()));
                return StorageProvider.Local;

            case "r2":
                AddR2Storage(services, configuration);
                return StorageProvider.R2;

            default:
                throw new InvalidOperationException(
                    $"Storage:Provider '{configured}' is not recognised. Supported values: " +
                    "'local' (development only) and 'r2'.");
        }
    }

    private static void AddR2Storage(IServiceCollection services, IConfiguration configuration)
    {
        var r2 = configuration.GetSection($"{StorageSettings.SectionName}:R2").Get<R2Settings>()
                 ?? new R2Settings();

        // Named individually rather than as one "R2 is misconfigured",
        // because the failure is read at deploy time by someone who needs
        // to know which secret they missed.
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(r2.BucketName)) missing.Add("Storage__R2__BucketName");
        if (string.IsNullOrWhiteSpace(r2.ServiceUrl)) missing.Add("Storage__R2__ServiceUrl");
        if (string.IsNullOrWhiteSpace(r2.AccessKeyId)) missing.Add("Storage__R2__AccessKeyId");
        if (string.IsNullOrWhiteSpace(r2.SecretAccessKey)) missing.Add("Storage__R2__SecretAccessKey");

        if (missing.Count > 0)
            throw new InvalidOperationException(
                $"Storage:Provider is 'r2' but {string.Join(", ", missing)} " +
                (missing.Count == 1 ? "is" : "are") + " not set. Supply them through user secrets " +
                "locally and environment variables in production. ServiceUrl is the S3 API endpoint " +
                "(https://<account-id>.r2.cloudflarestorage.com), which is not the public URL images " +
                "are read from — that one is Storage:PublicBaseUrl.");

        if (!Uri.TryCreate(r2.ServiceUrl, UriKind.Absolute, out _))
            throw new InvalidOperationException(
                $"Storage:R2:ServiceUrl must be an absolute URL; got \"{r2.ServiceUrl}\".");

        services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client(
            new BasicAWSCredentials(r2.AccessKeyId, r2.SecretAccessKey),
            new AmazonS3Config
            {
                ServiceURL = r2.ServiceUrl,
                // R2 exposes one endpoint for every bucket, so the bucket
                // has to travel in the path rather than the hostname.
                ForcePathStyle = true,
                // R2 has no regions. The SDK still needs a region name to
                // build the SigV4 signature, and "auto" is what Cloudflare
                // documents.
                AuthenticationRegion = "auto",
            }));

        services.AddSingleton<IFileStorage>(sp => new R2FileStorage(
            sp.GetRequiredService<IAmazonS3>(),
            r2.BucketName!,
            sp.GetRequiredService<ILogger<R2FileStorage>>()));
    }

    /// <summary>
    /// Picks the <see cref="IEmailSender"/> implementation based on
    /// <c>Email:Provider</c>. The "log" provider is the default so a
    /// fresh clone runs end-to-end without an external account — the
    /// rendered email shows up in the application log.
    ///
    /// An unrecognised value is a startup failure, not a silent fallback.
    /// Previously anything other than "resend" degraded to log-only, so a
    /// typo in production ("Resnd", "RESEND ") stopped every customer
    /// email with no error anywhere — the app looked healthy and simply
    /// never sent anything. (GC-007 · S9)
    /// </summary>
    private static void AddEmailSender(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmailSettings>(configuration.GetSection(EmailSettings.SectionName));
        services.AddScoped<OrderConfirmationEmailBuilder>();

        var configured = configuration.GetValue<string>("Email:Provider");
        var provider = configured?.Trim().ToLowerInvariant();

        switch (provider)
        {
            case "resend":
                services.AddHttpClient<IEmailSender, ResendEmailSender>();
                break;

            // Absent is intentional: a fresh clone with no Email section
            // still runs, which is the point of the log sender.
            case null or "" or "log":
                services.AddSingleton<IEmailSender, LoggingEmailSender>();
                break;

            default:
                throw new InvalidOperationException(
                    $"Email:Provider '{configured}' is not recognised. " +
                    "Use 'log' (development) or 'resend'. Leaving it unset also " +
                    "selects the log provider.");
        }
    }
}
