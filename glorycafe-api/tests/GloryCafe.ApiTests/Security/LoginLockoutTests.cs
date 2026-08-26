using System.Net;
using System.Net.Http.Json;
using GloryCafe.ApiTests.Infrastructure;
using GloryCafe.Application.Common.Auth;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GloryCafe.ApiTests.Security;

/// <summary>
/// S4: the login had no lockout and no decoy hash.
///
/// The rate limiter caps the endpoint at 5 attempts a minute per IP, but
/// it cannot see a slow run against one account from a different address
/// each time. These cover the account-side half.
///
/// Every test seeds its own administrator: the lockout is persistent
/// state, and a test that locked the shared one would take the rest of
/// the suite with it.
/// </summary>
public class LoginLockoutTests : ApiTestBase
{
    private const string GoodPassword = "Correct-Horse-9";

    public LoginLockoutTests(GloryCafeApiFixture fixture) : base(fixture) { }

    [Fact]
    public async Task Enough_wrong_passwords_lock_the_account()
    {
        using var client = CreateClient();
        var email = await SeedAdminAsync();

        var limit = new LoginSecuritySettings().MaxFailedAttempts;

        for (var attempt = 1; attempt < limit; attempt++)
        {
            var response = await AttemptAsync(client, email, "wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        var locking = await AttemptAsync(client, email, "wrong");
        Assert.Equal(HttpStatusCode.Locked, locking.StatusCode);
    }

    /// <summary>
    /// The one that makes the lockout worth having. If the right password
    /// still worked, the whole thing would be a counter that logs.
    /// </summary>
    [Fact]
    public async Task Once_locked_even_the_correct_password_is_refused()
    {
        using var client = CreateClient();
        var email = await SeedAdminAsync();

        await ExhaustAttemptsAsync(client, email);

        var response = await AttemptAsync(client, email, GoodPassword);

        Assert.Equal(HttpStatusCode.Locked, response.StatusCode);
    }

    /// <summary>
    /// 423, not 429. The rate limiter owns 429 and it clears in a minute;
    /// a client that collapsed the two would tell a locked-out owner to
    /// wait a minute, fifteen times over.
    /// </summary>
    [Fact]
    public async Task The_lockout_is_distinguishable_from_the_rate_limiter()
    {
        using var client = CreateClient();
        var email = await SeedAdminAsync();

        await ExhaustAttemptsAsync(client, email);

        var response = await AttemptAsync(client, email, GoodPassword);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Locked, response.StatusCode);
        // The remaining time has to reach the person reading the screen,
        // or "locked" is indistinguishable from "broken".
        Assert.Contains("minute", body);
    }

    [Fact]
    public async Task The_lock_lifts_when_it_expires()
    {
        using var client = CreateClient();
        var email = await SeedAdminAsync();

        await ExhaustAttemptsAsync(client, email);
        Assert.Equal(
            HttpStatusCode.Locked,
            (await AttemptAsync(client, email, GoodPassword)).StatusCode);

        // Rewinding the stored deadline rather than waiting fifteen
        // minutes. It is the same field the handler reads.
        await WriteAsync(async db =>
        {
            var user = await db.AdminUsers.SingleAsync(u => u.Email == email);
            user.LockedOutUntil = DateTime.UtcNow.AddSeconds(-1);
        });

        var response = await AttemptAsync(client, email, GoodPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// Expiring the lock has to expire the RUN as well.
    ///
    /// Leaving the counter at the limit means the first mistyped password
    /// after the wait takes it to eleven, trips the check again, and locks
    /// for another fifteen minutes. The owner waits, fat-fingers once, and
    /// is locked out again — which turns a 15-minute inconvenience into an
    /// unbounded one for anyone having a bad morning.
    /// </summary>
    [Fact]
    public async Task An_expired_lock_also_forgives_the_failures_that_caused_it()
    {
        using var client = CreateClient();
        var email = await SeedAdminAsync();

        await ExhaustAttemptsAsync(client, email);

        await WriteAsync(async db =>
        {
            var user = await db.AdminUsers.SingleAsync(u => u.Email == email);
            user.LockedOutUntil = DateTime.UtcNow.AddSeconds(-1);
        });

        // A WRONG password after the wait. The previous test only covered
        // the right one, which is why this gap survived.
        var response = await AttemptAsync(client, email, "wrong");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var state = await QueryAsync(db => db.AdminUsers
            .Where(u => u.Email == email)
            .Select(u => new { u.FailedLoginAttempts, u.LockedOutUntil })
            .SingleAsync());

        Assert.Equal(1, state.FailedLoginAttempts);
        Assert.Null(state.LockedOutUntil);
    }

    /// <summary>
    /// The counter measures a RUN of failures, not a lifetime total.
    /// Without the reset, an account would eventually lock on its
    /// tenth-ever typo, months apart.
    /// </summary>
    [Fact]
    public async Task A_successful_sign_in_clears_the_run_of_failures()
    {
        using var client = CreateClient();
        var email = await SeedAdminAsync();

        for (var i = 0; i < 5; i++)
            await AttemptAsync(client, email, "wrong");

        Assert.Equal(
            HttpStatusCode.OK,
            (await AttemptAsync(client, email, GoodPassword)).StatusCode);

        var attempts = await QueryAsync(db => db.AdminUsers
            .Where(u => u.Email == email)
            .Select(u => u.FailedLoginAttempts)
            .SingleAsync());

        Assert.Equal(0, attempts);
    }

    [Fact]
    public async Task An_unknown_address_is_refused_without_locking_anything()
    {
        using var client = CreateClient();

        for (var i = 0; i < 15; i++)
        {
            var response = await AttemptAsync(client, $"ghost-{Guid.NewGuid():N}@apitests.local", "wrong");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    /// <summary>
    /// The decoy hash, asserted by counting work rather than by timing a
    /// stopwatch — a timing assertion on a shared CI runner is a flake
    /// waiting to happen, and it would be measuring the machine as much as
    /// the code.
    ///
    /// The property that matters is that BOTH branches hash. Before this,
    /// `user is null` short-circuited and an unknown address skipped BCrypt
    /// entirely, which at work factor 12 is plainly visible from outside.
    /// </summary>
    [Fact]
    public async Task An_unknown_address_still_costs_a_full_hash_verification()
    {
        var hasher = new CountingPasswordHasher(GetService<IPasswordHasher>());

        using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IPasswordHasher>(hasher)));

        using var client = factory.CreateClient();

        await AttemptAsync(client, $"ghost-{Guid.NewGuid():N}@apitests.local", "wrong");

        Assert.Equal(1, hasher.VerifyCount);

        // Counting the call is not enough, and the first version of this
        // test learned that the hard way: passing "" to Verify still
        // counts as a call, and BCrypt rejects it instantly — which
        // restores the exact timing gap the decoy exists to close. What
        // has to be true is that the value verified against is a REAL
        // hash at the SAME cost as a stored one.
        var verified = Assert.Single(hasher.VerifiedAgainst);

        Assert.StartsWith("$2", verified);
        Assert.Equal(GetService<IPasswordHasher>().Hash("x")[..7], verified[..7]);
    }

    /// <summary>
    /// And the decoy has to be a real hash at the same work factor: one
    /// produced at a cheaper cost would restore the very gap it closes.
    /// </summary>
    [Fact]
    public void The_decoy_is_a_bcrypt_hash_at_the_same_cost_as_a_real_one()
    {
        var hasher = GetService<IPasswordHasher>();

        var real = hasher.Hash("anything");
        var decoy = hasher.DecoyHash;

        // "$2a$12$..." — the work factor is the segment that decides how
        // long Verify takes.
        Assert.Equal(real[..7], decoy[..7]);
        Assert.False(hasher.Verify("anything", decoy));
    }

    private async Task ExhaustAttemptsAsync(HttpClient client, string email)
    {
        var limit = new LoginSecuritySettings().MaxFailedAttempts;

        for (var attempt = 0; attempt < limit; attempt++)
            await AttemptAsync(client, email, "wrong");
    }

    private Task<HttpResponseMessage> AttemptAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/admin/auth/login", new { email, password }, Json);

    private async Task<string> SeedAdminAsync()
    {
        var email = $"lockout-{Guid.NewGuid():N}@apitests.local";
        var hasher = GetService<IPasswordHasher>();

        await WriteAsync(db =>
        {
            db.AdminUsers.Add(new AdminUser
            {
                Email = email,
                DisplayName = "Lockout Test Admin",
                PasswordHash = hasher.Hash(GoodPassword),
                MustChangePassword = false,
                CreatedAt = DateTime.UtcNow,
            });
            return Task.CompletedTask;
        });

        return email;
    }

    /// <summary>
    /// Delegates to the real hasher — the cost has to stay real — and
    /// counts the calls.
    /// </summary>
    private sealed class CountingPasswordHasher : IPasswordHasher
    {
        private readonly IPasswordHasher _inner;
        private readonly List<string> _verifiedAgainst = new();
        private int _verifyCount;

        public CountingPasswordHasher(IPasswordHasher inner) => _inner = inner;

        public int VerifyCount => Volatile.Read(ref _verifyCount);

        /// <summary>The hashes Verify was asked to check against.</summary>
        public IReadOnlyList<string> VerifiedAgainst
        {
            get { lock (_verifiedAgainst) { return _verifiedAgainst.ToArray(); } }
        }

        public string DecoyHash => _inner.DecoyHash;

        public string Hash(string password) => _inner.Hash(password);

        public bool Verify(string password, string passwordHash)
        {
            Interlocked.Increment(ref _verifyCount);
            lock (_verifiedAgainst) { _verifiedAgainst.Add(passwordHash); }
            return _inner.Verify(password, passwordHash);
        }
    }
}
