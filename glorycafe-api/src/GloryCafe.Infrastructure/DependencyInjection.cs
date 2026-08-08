using GloryCafe.Application.Common.Email;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Shop;
using GloryCafe.Infrastructure.Auth;
using GloryCafe.Infrastructure.Common;
using GloryCafe.Infrastructure.Email;
using GloryCafe.Infrastructure.Persistence;
using GloryCafe.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPublicTokenGenerator, PublicTokenGenerator>();

        services.AddScoped<IOrderNumberAllocator, PostgresOrderNumberAllocator>();
        services.AddScoped<DbInitializer>();

        AddEmailSender(services, configuration);

        return services;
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
