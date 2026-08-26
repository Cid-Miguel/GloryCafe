using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GloryCafe.API.Hubs;
using GloryCafe.API.Commands;
using GloryCafe.API.Infrastructure;
using GloryCafe.API.Observability;
using GloryCafe.API.Realtime;
using GloryCafe.Application;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Infrastructure;
using GloryCafe.Infrastructure.Auth;
using GloryCafe.Infrastructure.Persistence;
using GloryCafe.Infrastructure.Persistence.Seeding;
using GloryCafe.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

// One-off administrative commands run instead of the web host, and they
// run first — before every guard below, because none of those has
// anything to do with inserting a row and an operator locked out of the
// panel should not have to satisfy the web server to get back in.
//
// Seeding happens only in Development (S5), so a production database has
// no administrator and no way to reach the panel that creates the rest.
// This is that way. See docs/RUNBOOK.md.
if (AdminCommandLine.IsAdminCommand(args))
    return await AdminCommandLine.RunAsync(args);

var builder = WebApplication.CreateBuilder(args);

// Belt-and-suspenders: WebApplication.CreateBuilder already adds User
// Secrets in Development, but a missing/relocated secrets file shouldn't
// crash the app — env vars are an equally valid source for the same
// keys and what production uses. The validation a few lines below
// catches missing values from any source.
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true, reloadOnChange: true);
}

// Logging first: every guard below this line throws on misconfiguration,
// and a startup failure that is not written anywhere is a deploy that
// fails silently.
builder.ConfigureSerilog();
builder.ConfigureSentry();

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// "*" answers to any Host header. Nothing here builds absolute URLs from
// the request host today, so this is defence in depth rather than a live
// hole — but the moment something does (a password-reset link, an
// absolute image URL), a wildcard turns it into cache poisoning. It fails
// at startup instead of defaulting, because a wildcard left in place is
// invisible until it is exploited. (GC-007 · S10)
if (!builder.Environment.IsDevelopment())
{
    const string HostsHelp =
        "Set AllowedHosts to a semicolon-separated list with no spaces, e.g. " +
        "\"glorycafe.com.au;www.glorycafe.com.au\". Include whatever Host header the " +
        "platform's health check sends, or /health will start failing and the deploy " +
        "will never go green.";

    var entries = (builder.Configuration["AllowedHosts"] ?? string.Empty)
        .Split(';', StringSplitOptions.RemoveEmptyEntries);

    if (entries.Length == 0)
        throw new InvalidOperationException(
            $"AllowedHosts is not configured. {HostsHelp}");

    // The three values HostFilteringOptions.IsTopLevelWildcard honours.
    // "0.0.0.0" and "[::]" disable host filtering just as completely as
    // "*" does, and they look like ordinary bind addresses — which is
    // exactly why they need naming. Measured against the running app,
    // not assumed; see HostFilteringTests.
    var wildcard = entries.FirstOrDefault(entry =>
        entry.Trim() is "*" or "0.0.0.0" or "[::]");

    if (wildcard is not null)
        throw new InvalidOperationException(
            $"AllowedHosts contains the wildcard \"{wildcard.Trim()}\", which disables host " +
            $"filtering entirely. {HostsHelp}");

    // The framework splits on ';' but never trims, so " www.glorycafe.com.au"
    // is a literal that no real Host header can match: the hostname is
    // silently dead and every request to it gets a 400. This rejects such
    // an entry rather than trimming it, so that a configuration which
    // starts is a configuration that behaves the way it reads.
    var padded = entries.FirstOrDefault(entry => entry != entry.Trim());

    if (padded is not null)
        throw new InvalidOperationException(
            $"AllowedHosts entry \"{padded}\" has surrounding whitespace. Host matching is " +
            $"exact, so this host would never match and every request to it would be " +
            $"rejected with 400. {HostsHelp}");
}

const string CorsPolicyName = "GloryCafeCors";
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

// appsettings.json ships the two localhost origins the Vite dev server
// uses, so a fresh clone runs with no configuration at all. They must
// never survive into a deployment, and the way they survive is subtle:
// **an environment variable overrides an array element, it does not
// replace the array.** Setting Cors__AllowedOrigins__0 to the real site
// leaves index 1 exactly where it was, and the API goes on accepting
// credentialed requests from https://localhost:5173.
//
// The defaults stay in appsettings.json rather than moving to
// appsettings.Development.json for the same reason Storage:PublicBaseUrl
// does: that file is gitignored, so a fresh clone and CI would both come
// up unable to talk to their own frontend.
//
// So the leftover is made loud instead of silent. An operator who
// overrides only index 0 gets a startup failure naming the index they
// missed, rather than a working deployment with a hole in it.
if (!builder.Environment.IsDevelopment())
{
    var loopback = allowedOrigins.FirstOrDefault(origin =>
        Uri.TryCreate(origin, UriKind.Absolute, out var parsed) && parsed.IsLoopback);

    if (loopback is not null)
    {
        var index = Array.IndexOf(allowedOrigins, loopback);

        throw new InvalidOperationException(
            $"Cors:AllowedOrigins[{index}] is still the development default (\"{loopback}\"). " +
            "An environment variable overrides one element of an array, it does not replace " +
            "the array, so overriding only index 0 leaves the rest of the development origins " +
            $"in place. Set Cors__AllowedOrigins__{index} as well — every index that " +
            "appsettings.json defines has to be given a real value.");
    }
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowCredentials()
              .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS");
    });
});

// Per-minute permit counts, overridable via RateLimiting:* so an operator
// can retune them without a redeploy. The defaults are the values these
// policies have always had. They will need retuning once the app runs
// behind a real proxy (S3): a cafe's customers can share one NAT address,
// and today every request from one IP shares one bucket.
var rateLimits = builder.Configuration.GetSection("RateLimiting");
var globalPermitLimit = rateLimits.GetValue("GlobalPerMinute", 100);
var ordersPermitLimit = rateLimits.GetValue("OrdersPerMinute", 10);
var loginPermitLimit = rateLimits.GetValue("LoginPerMinute", 5);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        FixedWindowPerIp(httpContext, globalPermitLimit));

    options.AddPolicy("orders", httpContext =>
        FixedWindowPerIp(httpContext, ordersPermitLimit));

    options.AddPolicy("login", httpContext =>
        FixedWindowPerIp(httpContext, loginPermitLimit));
});

static RateLimitPartition<string> FixedWindowPerIp(HttpContext httpContext, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        });

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// Behind a proxy, RemoteIpAddress is the proxy unless the forwarded
// headers are processed — and they are only processed when the immediate
// peer is a known proxy. The defaults trust loopback only, so on any real
// host every request shared ONE rate-limit partition: login became 5/min
// for the entire internet. (GC-007 · S3)
//
// The common fix is to clear KnownProxies and KnownNetworks, which trusts
// X-Forwarded-For from ANY peer. That is not a fix, it is the same bug
// pointed the other way: anyone who can reach the app without going
// through the proxy then chooses their own client IP, and the rate limits
// this is meant to restore become trivially evadable.
//
// So the trusted set is configuration, and it defaults to EMPTY, which
// keeps the framework's own loopback-only behaviour — safe everywhere,
// correct in development, and deliberately not yet correct behind a
// proxy. Populate KnownProxies/KnownNetworks with the platform's actual
// front-end range at deploy time.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // One hop: exactly one proxy sits in front of the app. Without this
    // a client can prepend entries to X-Forwarded-For and have them
    // walked as if they came from further upstream.
    options.ForwardLimit = 1;

    var trustedProxies = builder.Configuration
        .GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
    var trustedNetworks = builder.Configuration
        .GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];

    if (trustedProxies.Length > 0 || trustedNetworks.Length > 0)
    {
        options.KnownProxies.Clear();
        // KnownIPNetworks, not the obsolete KnownNetworks: .NET 10 moved
        // this to the BCL's System.Net.IPNetwork, which also removes the
        // type ambiguity the HttpOverrides version used to create.
        options.KnownIPNetworks.Clear();

        foreach (var proxy in trustedProxies)
            options.KnownProxies.Add(IPAddress.Parse(proxy));

        foreach (var network in trustedNetworks)
            options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
    options.Preload = true;
});

var jwtSection = builder.Configuration.GetSection(JwtSettings.SectionName);
var jwt = jwtSection.Get<JwtSettings>()
    ?? throw new InvalidOperationException("Jwt configuration section is missing.");

if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
    throw new InvalidOperationException(
        "Jwt:SigningKey must be at least 32 characters. " +
        "In development, set it via `dotnet user-secrets set \"Jwt:SigningKey\" " +
        "\"<random base64>\"`. In production, set the env var Jwt__SigningKey.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        options.SaveToken = false;
        // Keep claim names as issued in the token. By default the
        // handler rewrites `sub`/`email`/etc. to legacy ClaimTypes.*
        // URIs, which makes downstream lookups by `JwtRegisteredClaimNames.Sub`
        // ("sub") miss the claim entirely.
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            // Only the algorithm we actually issue. Without this the
            // handler accepts anything the key material can verify, which
            // is the family of attacks that starts with an attacker
            // choosing the algorithm rather than the server. (GC-007 · S10)
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30)
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                    context.Token = accessToken;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });
// The JSON protocol SignalR uses is NOT the one AddControllers was just
// configured with — they are separate option trees. Without this the REST
// API reports a status as "Preparing" and the hub reports the same status
// as 2, and the client needs two vocabularies for one enum.
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// The platform routes traffic on this. It checks the database because an
// instance that cannot reach PostgreSQL serves 500s for every order —
// "the process is alive" is not the question worth answering.
// (GC-007 · I1)
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>("database")
    .AddCheck<BusinessTimeZoneHealthCheck>("business-timezone");

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

builder.Services.AddScoped<IOrderNotificationService, SignalROrderNotificationService>();

// The web root is an ASP.NET concept, so the API resolves it and the
// Infrastructure layer decides which storage provider uses it.
var webRootPath = string.IsNullOrWhiteSpace(builder.Environment.WebRootPath)
    ? Path.Combine(builder.Environment.ContentRootPath, "wwwroot")
    : builder.Environment.WebRootPath;

var storageProvider = builder.Services.AddStorage(
    builder.Configuration,
    webRootPath,
    builder.Environment.EnvironmentName);

var app = builder.Build();

// Migrations and seeding run only in Development. In any other environment
// the schema must be applied by an explicit release step before the app
// takes traffic, so a bad migration can never self-apply on deploy and the
// seeded admin cannot resurrect itself after being removed. (GC-007 · S5)
if (app.Environment.IsDevelopment())
{
    await app.Services.InitializeDatabaseAsync();
}

app.UseForwardedHeaders();

// Outermost, so the trace id is on the response no matter which layer
// below produced it.
app.UseTraceId();

// Ahead of the exception handler so its OnStarting callback is registered
// before anything downstream — including the handler itself — can fail.
// The callback, not this position, is what makes the headers survive
// the handler's Response.Clear(); see SecurityHeadersMiddleware.
// Only local storage serves assets from this origin. On R2 the images
// come from the bucket's own domain and nothing here is public, so the
// cross-origin relaxation would be a hole with no purpose.
app.UseSecurityHeaders(
    publicAssetPrefix: storageProvider == StorageProvider.Local ? "/uploads" : null);
// Outside the exception handler, not inside it. Inside, the request
// logger sees the raw exception and records Error with the status code
// nobody received: a NotFound reached the customer as 404 while the log
// and Sentry both called it a 500. Outside, it observes the response that
// was actually sent. Exceptions are still reported — GlobalExceptionHandler
// logs them itself, at the level they deserve.
app.UseRequestLogging();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Static file serving exists only to support local storage. With R2 the
// bucket serves its own objects, this application never handles an image
// request, and the whole block goes away — which is how S7 stops being a
// thing to get right rather than a thing to remember. (GC-007 · S7)
if (storageProvider == StorageProvider.Local)
{
    // The same root the storage writes to. Deriving it independently meant
    // a customised WebRootPath would have images saved in one directory
    // and served from another — silently, since both paths exist.
    var uploadsPath = Path.Combine(webRootPath, "uploads");
    Directory.CreateDirectory(uploadsPath);

    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(uploadsPath),
        RequestPath = "/uploads",
        OnPrepareResponse = ctx =>
        {
            ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=2592000";
            ctx.Context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        }
    });
}

app.UseRouting();
app.UseCors(CorsPolicyName);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<OrdersHub>(OrdersHub.Path);
// Anonymous by design: the customer's authorisation is the order token
// they pass to Subscribe, not a bearer token. See OrderStatusHub.
app.MapHub<OrderStatusHub>(OrderStatusHub.Path);

// Anonymous and exempt from the global rate limiter: the platform polls
// it every few seconds, and throttling it would take the instance out of
// rotation for being healthy too often. It returns only "Healthy" or
// "Unhealthy" — never the exception detail, which would tell an
// anonymous caller about the database.
app.MapHealthChecks("/health").DisableRateLimiting();

app.Run();

// The entry point returns int because the admin commands above exit with
// a status an operator can check.
return 0;

// Exposes the implicit Program class to WebApplicationFactory so the HTTP
// test suite can boot the real pipeline (GloryCafe.ApiTests).
public partial class Program { }
