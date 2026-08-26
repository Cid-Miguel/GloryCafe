using GloryCafe.Application.Common.Auth;
using GloryCafe.Application.Common.Exceptions;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Logging;
using GloryCafe.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GloryCafe.Application.Admin.Auth.Login;

public class LoginCommandHandler : IRequestHandler<LoginCommand, LoginResult>
{
    private readonly IApplicationDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IJwtTokenGenerator _tokenGenerator;
    private readonly IClock _clock;
    private readonly LoginSecuritySettings _settings;
    private readonly ILogger<LoginCommandHandler> _logger;

    public LoginCommandHandler(
        IApplicationDbContext db,
        IPasswordHasher hasher,
        IJwtTokenGenerator tokenGenerator,
        IClock clock,
        IOptions<LoginSecuritySettings> settings,
        ILogger<LoginCommandHandler> logger)
    {
        _db = db;
        _hasher = hasher;
        _tokenGenerator = tokenGenerator;
        _clock = clock;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<LoginResult> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        // Tracked, not AsNoTracking: a failure has to be recorded, and the
        // whole point of the lockout is that the count survives the request.
        var user = await _db.AdminUsers
            .FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        var now = _clock.UtcNow;

        if (user is not null && user.LockedOutUntil is { } lockedUntil)
        {
            if (lockedUntil > now)
                throw new AccountLockedException(lockedUntil, MinutesUntil(lockedUntil, now));

            // The lock has expired, and the run that caused it expires with
            // it. Leaving the counter at the limit would make the very next
            // mistyped password trip the check again and lock for another
            // fifteen minutes — so an owner who waits it out and then
            // fat-fingers once is locked out again, indefinitely, by
            // exactly the kind of mistake the wait was supposed to forgive.
            //
            // Persisted here rather than left to the paths below, because a
            // sign-in that then SUCCEEDS clears nothing (there is nothing
            // left to clear) and the stale row would survive.
            await ForgiveExpiredLockAsync(user, cancellationToken);
        }

        // Always verify SOMETHING. Short-circuiting on `user is null` skips
        // BCrypt entirely, and at work factor 12 that gap is measurable from
        // the outside — the response time alone answers "does this account
        // exist?". The decoy is a real hash at the same work factor, so both
        // branches cost the same. (GC-007 · S4)
        var passwordMatches = _hasher.Verify(
            request.Password,
            user?.PasswordHash ?? _hasher.DecoyHash);

        if (user is null || !passwordMatches)
        {
            if (user is not null && await RecordFailureAsync(user, now, cancellationToken))
            {
                // The attempt that trips the lock says so, rather than
                // reporting a bad password and leaving the person to
                // discover the lock by trying again. They just typed a
                // wrong password, so both messages are true; only one of
                // them tells them what to do next.
                throw new AccountLockedException(
                    user.LockedOutUntil!.Value,
                    MinutesUntil(user.LockedOutUntil.Value, now));
            }

            throw new InvalidCredentialsException();
        }

        await ClearFailuresAsync(user, cancellationToken);

        var token = _tokenGenerator.Generate(user);

        return new LoginResult(
            token.AccessToken,
            token.ExpiresAtUtc,
            user.DisplayName,
            user.MustChangePassword);
    }

    /// <summary>
    /// Wipes a lock whose deadline has passed, together with the failures
    /// behind it, so the account comes back exactly as it was before the
    /// bad run started.
    /// </summary>
    private async Task ForgiveExpiredLockAsync(AdminUser user, CancellationToken cancellationToken)
    {
        user.FailedLoginAttempts = 0;
        user.LockedOutUntil = null;

        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Counts the failure and locks the account once the run reaches the
    /// limit.
    ///
    /// Two concurrent failures can both read the same count and both write
    /// the same increment, losing one. That is accepted: this is a
    /// single-administrator panel behind a 5-per-minute rate limiter, so
    /// the race needs two simultaneous wrong passwords to shave one
    /// attempt off ten. Guarding it would cost a transaction on the
    /// hottest failure path for nothing.
    /// </summary>
    /// <returns>True when this failure is the one that locked the account.</returns>
    private async Task<bool> RecordFailureAsync(AdminUser user, DateTime now, CancellationToken cancellationToken)
    {
        user.FailedLoginAttempts++;

        var justLocked = user.FailedLoginAttempts >= _settings.MaxFailedAttempts;

        if (justLocked)
        {
            user.LockedOutUntil = now.AddMinutes(_settings.LockoutMinutes);

            // Warning, not Information: this is the line someone greps for
            // when the owner says they cannot get in. The address is
            // redacted for the same reason it is everywhere else — an
            // error log is the most widely shipped and longest retained.
            _logger.LogWarning(
                "Admin account {Email} locked until {LockedUntil:o} after {Attempts} failed sign-ins",
                Redact.Email(user.Email),
                user.LockedOutUntil,
                user.FailedLoginAttempts);
        }

        await _db.SaveChangesAsync(cancellationToken);

        return justLocked;
    }

    /// <summary>
    /// A success ends the run. Written only when there is something to
    /// clear, so an ordinary sign-in stays a read.
    /// </summary>
    private async Task ClearFailuresAsync(AdminUser user, CancellationToken cancellationToken)
    {
        if (user.FailedLoginAttempts == 0 && user.LockedOutUntil is null)
            return;

        user.FailedLoginAttempts = 0;
        user.LockedOutUntil = null;

        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Rounded up, so "1 minute" never means "any moment now" to someone
    /// who will retry immediately and be refused again.
    /// </summary>
    private static int MinutesUntil(DateTime lockedUntil, DateTime now) =>
        Math.Max(1, (int)Math.Ceiling((lockedUntil - now).TotalMinutes));
}
