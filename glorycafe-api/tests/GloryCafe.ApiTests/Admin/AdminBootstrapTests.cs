using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.API.Commands;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.ApiTests.Admin;

/// <summary>
/// The way into a production panel that has no administrator.
///
/// Seeding runs only in Development, so a freshly migrated production
/// database has schema and nobody who can log in. The runbook used to
/// prescribe raw SQL for this; this is the same thing with the password
/// generated rather than typed, so it never exists in shell history or a
/// process list.
///
/// The test that matters most is the last one: the generated password has
/// to actually work against the real login endpoint. Everything else here
/// is about rows.
/// </summary>
public class AdminBootstrapTests : ApiTestBase
{
    public AdminBootstrapTests(GloryCafeApiFixture fixture) : base(fixture) { }

    private static string UniqueEmail() => $"bootstrap-{Guid.NewGuid():N}@apitests.local";

    private async Task<T> WithDbAsync<T>(Func<ApplicationDbContext, IPasswordHasher, Task<T>> body)
    {
        using var scope = Fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        return await body(db, hasher);
    }

    [Fact]
    public async Task Creating_an_administrator_returns_a_password_and_forces_rotation()
    {
        var email = UniqueEmail();

        var result = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        Assert.Equal(AdminBootstrapOutcome.Created, result.Outcome);
        Assert.NotNull(result.Password);

        var admin = await QueryAsync(db =>
            db.AdminUsers.SingleAsync(u => u.Email == email));

        Assert.True(admin.MustChangePassword);
        Assert.Equal("Bootstrap Test", admin.DisplayName);
    }

    /// <summary>
    /// The hash is what is stored; the password must not be recoverable
    /// from the row.
    /// </summary>
    [Fact]
    public async Task The_password_is_not_stored_in_readable_form()
    {
        var email = UniqueEmail();

        var result = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        var admin = await QueryAsync(db => db.AdminUsers.SingleAsync(u => u.Email == email));

        Assert.DoesNotContain(result.Password!, admin.PasswordHash);
        Assert.StartsWith("$2", admin.PasswordHash);
    }

    /// <summary>
    /// Creating over an existing administrator would be a quiet way to
    /// gain a second account. It refuses, and points at the other verb.
    /// </summary>
    [Fact]
    public async Task Creating_twice_refuses_rather_than_adding_a_second_account()
    {
        var email = UniqueEmail();

        await WithDbAsync((db, hasher) => AdminBootstrap.CreateAsync(db, hasher, email, "First"));

        var second = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Second"));

        Assert.Equal(AdminBootstrapOutcome.AlreadyExists, second.Outcome);
        Assert.Null(second.Password);

        var count = await QueryAsync(db => db.AdminUsers.CountAsync(u => u.Email == email));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Resetting_a_password_issues_a_new_one_and_forces_rotation_again()
    {
        var email = UniqueEmail();

        var created = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        var reset = await WithDbAsync((db, hasher) =>
            AdminBootstrap.ResetPasswordAsync(db, hasher, email));

        Assert.Equal(AdminBootstrapOutcome.PasswordReset, reset.Outcome);
        Assert.NotEqual(created.Password, reset.Password);

        var admin = await QueryAsync(db => db.AdminUsers.SingleAsync(u => u.Email == email));
        Assert.True(admin.MustChangePassword);
    }

    [Fact]
    public async Task Resetting_an_unknown_administrator_reports_it_rather_than_creating_one()
    {
        var email = UniqueEmail();

        var result = await WithDbAsync((db, hasher) =>
            AdminBootstrap.ResetPasswordAsync(db, hasher, email));

        Assert.Equal(AdminBootstrapOutcome.NotFound, result.Outcome);
        Assert.Equal(0, await QueryAsync(db => db.AdminUsers.CountAsync(u => u.Email == email)));
    }

    /// <summary>
    /// The login path lowercases the address. An operator typing the email
    /// with capitals must not create an account nobody can sign into.
    /// </summary>
    [Fact]
    public async Task The_email_is_normalised_the_way_the_login_normalises_it()
    {
        var email = UniqueEmail();

        await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, $"  {email.ToUpperInvariant()}  ", "Bootstrap"));

        Assert.Equal(1, await QueryAsync(db => db.AdminUsers.CountAsync(u => u.Email == email)));
    }

    /// <summary>
    /// An address this accepts and the login rejects is the precise
    /// failure this command exists to prevent: an operator holding a
    /// freshly printed password that the panel will never take, with
    /// nothing on screen explaining why.
    /// </summary>
    [Theory]
    [InlineData("no-arroba")]
    [InlineData("dos@@arrobas.com")]
    [InlineData("con espacio@ejemplo.com")]
    [InlineData("@sin-local")]
    [InlineData("sin-dominio@")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Refuses_an_address_the_login_would_reject(string email)
    {
        var result = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        Assert.Equal(AdminBootstrapOutcome.InvalidEmail, result.Outcome);
        Assert.Null(result.Password);
    }

    /// <summary>200 is the column's limit and the login validator's.</summary>
    [Fact]
    public async Task Refuses_an_address_longer_than_the_column()
    {
        var email = new string('a', 195) + "@x.com";

        var result = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        Assert.Equal(AdminBootstrapOutcome.InvalidEmail, result.Outcome);
    }

    /// <summary>
    /// The invariant behind the validation, asserted end to end rather
    /// than by comparing two regexes: whatever the command accepts, the
    /// real login endpoint must also accept. A rule stricter than the
    /// login would reject addresses that work.
    /// </summary>
    [Theory]
    [InlineData("owner")]
    [InlineData("owner.with.dots")]
    [InlineData("owner+tag")]
    [InlineData("owner_underscore")]
    public async Task Whatever_it_accepts_the_login_endpoint_also_accepts(string localPart)
    {
        var email = $"{localPart}-{Guid.NewGuid():N}@apitests.local";

        var created = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        Assert.Equal(AdminBootstrapOutcome.Created, created.Outcome);

        using var client = CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/admin/auth/login",
            new { email, password = created.Password });

        await AssertStatusAsync(HttpStatusCode.OK, response);
    }

    /// <summary>
    /// The one that matters. A password that reads well on a terminal and
    /// does not open the panel is worse than no command at all — the
    /// operator would be locked out with no way to tell why.
    /// </summary>
    [Fact]
    public async Task The_generated_password_actually_signs_in()
    {
        var email = UniqueEmail();

        var result = await WithDbAsync((db, hasher) =>
            AdminBootstrap.CreateAsync(db, hasher, email, "Bootstrap Test"));

        using var client = CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/admin/auth/login",
            new { email, password = result.Password });

        await AssertStatusAsync(HttpStatusCode.OK, response);

        var session = (await response.Content.ReadFromJsonAsync<LoginResponse>(Json))!;
        Assert.True(session.MustChangePassword);
    }
}
