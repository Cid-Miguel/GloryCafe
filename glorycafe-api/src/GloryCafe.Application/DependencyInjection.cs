using System.Reflection;
using FluentValidation;
using GloryCafe.Application.Common.Behaviors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);

        // Guarantees IOptions<OpeningHoursSettings> always resolves, even
        // when no configuration is bound (Infrastructure does that). An
        // unbound instance has no trading days, which PickupWindow reads
        // as "hours unknown" and lets through — a suite that composes only
        // AddApplication keeps working instead of failing to resolve a
        // validator.
        services.AddOptions();

        return services;
    }
}
