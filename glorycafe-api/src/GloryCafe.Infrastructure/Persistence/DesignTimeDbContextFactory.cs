using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GloryCafe.Infrastructure.Persistence;

/// <summary>
/// Builds an <see cref="ApplicationDbContext"/> for the EF tooling without
/// starting the application.
/// <para>
/// The tooling's default is to boot the API's host and take the DbContext
/// out of its container. That stopped working once startup began failing
/// fast on missing configuration: generating a migration, or bundling one
/// into the container image, has nothing to do with signing keys or image
/// origins, but the host refuses to build without them. Rather than
/// feeding the build a set of fake secrets — which would need extending
/// every time a guard is added, and would rot the first time someone
/// forgot — the tooling gets its own path in here.
/// </para>
/// <para>
/// The connection string is read from the environment and otherwise falls
/// back to a placeholder that is deliberately unusable. Generating SQL
/// only needs the provider, so the placeholder is enough for
/// <c>migrations add</c>, <c>migrations bundle</c> and
/// <c>has-pending-model-changes</c>. Anything that touches a real database
/// — <c>database update</c>, <c>migrations list</c> — needs
/// <c>ConnectionStrings__DefaultConnection</c> set, and fails to connect
/// rather than reaching the wrong one if it is not.
/// </para>
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    private const string UnusablePlaceholder =
        "Host=design-time.invalid;Database=glorycafe;Username=design-time;Password=design-time";

    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? UnusablePlaceholder;

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new ApplicationDbContext(options);
    }
}
