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
    /// </summary>
    private static void AddEmailSender(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EmailSettings>(configuration.GetSection(EmailSettings.SectionName));
        services.AddScoped<OrderConfirmationEmailBuilder>();

        var provider = configuration.GetValue<string>("Email:Provider")?.Trim().ToLowerInvariant();

        if (provider == "resend")
        {
            services.AddHttpClient<IEmailSender, ResendEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, LoggingEmailSender>();
        }
    }
}
