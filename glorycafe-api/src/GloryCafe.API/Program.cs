using System.Net;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GloryCafe.API.Hubs;
using GloryCafe.API.Infrastructure;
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

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

const string CorsPolicyName = "GloryCafeCors";
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? Array.Empty<string>();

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
        options.KnownNetworks.Clear();

        foreach (var proxy in trustedProxies)
            options.KnownProxies.Add(IPAddress.Parse(proxy));

        foreach (var network in trustedNetworks)
        {
            // Fully qualified: System.Net has its own IPNetwork, and the
            // one KnownNetworks wants is the HttpOverrides type.
            var parts = network.Split('/');
            options.KnownNetworks.Add(
                new Microsoft.AspNetCore.HttpOverrides.IPNetwork(
                    IPAddress.Parse(parts[0]), int.Parse(parts[1])));
        }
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
builder.Services.AddSignalR();
builder.Services.AddOpenApi();

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// The platform routes traffic on this. It checks the database because an
// instance that cannot reach PostgreSQL serves 500s for every order —
// "the process is alive" is not the question worth answering.
// (GC-007 · I1)
builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>("database");

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

builder.Services.AddScoped<IOrderNotificationService, SignalROrderNotificationService>();

builder.Services.AddSingleton<IFileStorage>(sp =>
{
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    var webRoot = string.IsNullOrWhiteSpace(env.WebRootPath)
        ? Path.Combine(env.ContentRootPath, "wwwroot")
        : env.WebRootPath;
    Directory.CreateDirectory(webRoot);
    return new LocalFileStorage(webRoot, sp.GetRequiredService<ILogger<LocalFileStorage>>());
});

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
app.UseExceptionHandler();
app.UseSecurityHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

var uploadsPath = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads");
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

app.UseRouting();
app.UseCors(CorsPolicyName);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<OrdersHub>(OrdersHub.Path);

// Anonymous and exempt from the global rate limiter: the platform polls
// it every few seconds, and throttling it would take the instance out of
// rotation for being healthy too often. It returns only "Healthy" or
// "Unhealthy" — never the exception detail, which would tell an
// anonymous caller about the database.
app.MapHealthChecks("/health").DisableRateLimiting();

app.Run();

// Exposes the implicit Program class to WebApplicationFactory so the HTTP
// test suite can boot the real pipeline (GloryCafe.ApiTests).
public partial class Program { }
