using GloryCafe.Application;
using GloryCafe.Application.Common.Email;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.IntegrationTests.Fakes;
using GloryCafe.Infrastructure.Common;
using GloryCafe.Infrastructure.Persistence;
using GloryCafe.Infrastructure.Shop;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.IntegrationTests.Infrastructure;

/// <summary>
/// Base for tests that exercise MediatR handlers against the real PostgreSQL
/// container. Each test gets an empty database and a fresh service provider,
/// so collected fakes never leak between tests.
///
/// Concrete test classes must carry
/// <c>[Collection(IntegrationTestCollection.Name)]</c>.
/// </summary>
public abstract class IntegrationTestBase : IAsyncLifetime
{
    private readonly PostgresTestDatabase _database;
    private ServiceProvider _provider = null!;

    protected IntegrationTestBase(PostgresTestDatabase database) => _database = database;

    protected FakeClock Clock { get; } = new();

    protected FakeEmailSender EmailSender { get; } = new();

    protected FakeOrderNotificationService Notifications { get; } = new();

    public async Task InitializeAsync()
    {
        await _database.ResetAsync();
        _provider = BuildServiceProvider();
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    /// <summary>
    /// Sends a request through the real MediatR pipeline, including the
    /// FluentValidation behavior, in its own scope — the same way the API
    /// controllers do.
    /// </summary>
    protected async Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request)
    {
        using var scope = _provider.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        return await mediator.Send(request);
    }

    /// <summary>Reads from the database through a scope the handler never used.</summary>
    protected async Task<TResult> QueryAsync<TResult>(Func<ApplicationDbContext, Task<TResult>> query)
    {
        using var scope = _provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await query(context);
    }

    /// <summary>Applies arbitrary test data and saves it.</summary>
    protected async Task WriteAsync(Func<ApplicationDbContext, Task> write)
    {
        using var scope = _provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await write(context);
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Composes only what the order workflow needs. The production
    /// <c>AddInfrastructure</c> is deliberately bypassed: it demands JWT and
    /// email configuration this suite has no business supplying, and it would
    /// bind the real clock, mail sender and notification service.
    /// </summary>
    private ServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();

        services.AddLogging();

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(_database.ConnectionString));
        services.AddScoped<IApplicationDbContext>(sp =>
            sp.GetRequiredService<ApplicationDbContext>());

        // Real application pipeline: handlers, validators, ValidationBehavior.
        services.AddApplication();

        // Real infrastructure for everything the database owns.
        services.AddScoped<IOrderNumberAllocator, PostgresOrderNumberAllocator>();
        services.AddSingleton<IPublicTokenGenerator, PublicTokenGenerator>();
        services.AddScoped<OrderConfirmationEmailBuilder>();
        // The real one, not a fake: the pause lives in a table, so this is
        // one of the pieces the database owns.
        services.AddScoped<IShopAvailability, ShopAvailability>();

        // Fakes for the pieces that would otherwise leave the process.
        services.AddSingleton<IClock>(Clock);
        services.AddSingleton<IEmailSender>(EmailSender);
        services.AddSingleton<IOrderNotificationService>(Notifications);

        return services.BuildServiceProvider();
    }
}
