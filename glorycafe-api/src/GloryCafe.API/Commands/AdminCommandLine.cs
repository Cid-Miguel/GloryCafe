using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Infrastructure.Auth;
using GloryCafe.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.API.Commands;

/// <summary>
/// Runs the admin bootstrap as a one-off command instead of starting the
/// web host.
/// <para>
/// It builds its own configuration and its own two services rather than
/// reusing the application's startup. That is deliberate: startup fails
/// fast on <c>AllowedHosts</c>, on the storage provider and on the image
/// origin, and none of those has anything to do with inserting a row. An
/// operator locked out of the panel should not have to satisfy the web
/// server's requirements to get back in.
/// </para>
/// <para>
/// Deployed as a one-off machine running this image with a different
/// command — the same mechanism <c>release_command</c> uses, which is
/// already known to work against this image.
/// </para>
/// </summary>
public static class AdminCommandLine
{
    public const string CreateVerb = "create-admin";
    public const string ResetVerb = "reset-admin-password";

    public static bool IsAdminCommand(string[] args) =>
        args.Length > 0 && args[0] is CreateVerb or ResetVerb;

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 2 || string.IsNullOrWhiteSpace(args[1]))
        {
            Console.Error.WriteLine($"Usage: {args[0]} <email> [display name]");
            return 2;
        }

        var email = args[1];
        var displayName = args.Length > 2 && !string.IsNullOrWhiteSpace(args[2])
            ? args[2]
            : "Glory Cafe Admin";

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("DefaultConnection");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Console.Error.WriteLine(
                "ConnectionStrings__DefaultConnection is not set. This command talks to the " +
                "database directly and cannot do anything without it.");
            return 2;
        }

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        await using var db = new ApplicationDbContext(options);
        IPasswordHasher hasher = new BcryptPasswordHasher();

        try
        {
            var result = args[0] == CreateVerb
                ? await AdminBootstrap.CreateAsync(db, hasher, email, displayName)
                : await AdminBootstrap.ResetPasswordAsync(db, hasher, email);

            return Report(result, email);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed: {ex.Message}");
            return 1;
        }
    }

    private static int Report(AdminBootstrapResult result, string email)
    {
        switch (result.Outcome)
        {
            // 2, like the other usage errors: the operator mistyped
            // something and needs to run it again, not investigate state.
            case AdminBootstrapOutcome.InvalidEmail:
                Console.Error.WriteLine(
                    $"'{email}' is not an address the login endpoint would accept. " +
                    "It needs a single '@', no whitespace, and 200 characters or fewer. " +
                    "Creating the account anyway would leave you holding a password the " +
                    "panel refuses.");
                return 2;

            case AdminBootstrapOutcome.AlreadyExists:
                Console.Error.WriteLine(
                    $"An administrator already exists for {email}. Use " +
                    $"'{ResetVerb}' to give them a new password.");
                return 1;

            case AdminBootstrapOutcome.NotFound:
                Console.Error.WriteLine(
                    $"No administrator found for {email}. Use '{CreateVerb}' to create one.");
                return 1;

            default:
                var verb = result.Outcome == AdminBootstrapOutcome.Created
                    ? "Created"
                    : "Reset the password for";

                // stdout, and only here. This is the one moment the
                // password exists in readable form; it was never an
                // argument, so it is not in shell history or the process
                // list, and it stops working at first login.
                Console.WriteLine();
                Console.WriteLine($"{verb} administrator {email}");
                Console.WriteLine();
                Console.WriteLine($"    Temporary password: {result.Password}");
                Console.WriteLine();
                Console.WriteLine("Shown once. It is not stored anywhere in readable form and");
                Console.WriteLine("must be changed at first login before the panel will open.");
                Console.WriteLine();
                return 0;
        }
    }
}
