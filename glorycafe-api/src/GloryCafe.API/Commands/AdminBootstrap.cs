using System.Security.Cryptography;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using GloryCafe.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.API.Commands;

public enum AdminBootstrapOutcome
{
    Created,
    PasswordReset,
    AlreadyExists,
    NotFound,
    InvalidEmail,
}

public record AdminBootstrapResult(AdminBootstrapOutcome Outcome, string? Password);

/// <summary>
/// Creates the first administrator, or resets a locked-out one.
/// <para>
/// Seeding runs only in Development — that is the other half of the S5
/// fix, so a seeded admin cannot resurrect itself after being removed.
/// The consequence nobody had noticed is that a freshly migrated
/// production database has schema and <b>no administrator at all</b>, and
/// no way to reach the panel that creates everything else.
/// </para>
/// <para>
/// The password is <b>generated here, not accepted as an argument</b>. A
/// password passed on a command line survives in shell history, in the
/// process list, and in whatever the platform logs about the command it
/// ran. Generating it means there is nothing to leak before it exists,
/// and <c>MustChangePassword</c> makes it single-use anyway.
/// </para>
/// </summary>
public static class AdminBootstrap
{
    /// <summary>
    /// No look-alikes: this gets read off a terminal and typed into a
    /// browser once, by someone who is probably in a hurry. Dropping
    /// 0/O/1/l/I costs about four bits and removes the retry.
    /// </summary>
    private const string Alphabet = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private const int PasswordLength = 24;

    public static async Task<AdminBootstrapResult> CreateAsync(
        ApplicationDbContext db,
        IPasswordHasher hasher,
        string email,
        string displayName,
        CancellationToken cancellationToken = default)
    {
        var normalised = Normalise(email);

        if (!IsAcceptableEmail(normalised))
            return new(AdminBootstrapOutcome.InvalidEmail, null);

        if (await db.AdminUsers.AnyAsync(u => u.Email == normalised, cancellationToken))
            return new(AdminBootstrapOutcome.AlreadyExists, null);

        var password = GeneratePassword();

        db.AdminUsers.Add(new AdminUser
        {
            Email = normalised,
            DisplayName = displayName,
            PasswordHash = hasher.Hash(password),
            // Single use. Whoever runs this reads the password off a
            // terminal; it stops working the moment they log in.
            MustChangePassword = true,
            CreatedAt = DateTime.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken);

        return new(AdminBootstrapOutcome.Created, password);
    }

    /// <summary>
    /// The way back in when nobody can log in. Replaces the raw SQL the
    /// runbook used to prescribe.
    /// </summary>
    public static async Task<AdminBootstrapResult> ResetPasswordAsync(
        ApplicationDbContext db,
        IPasswordHasher hasher,
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalised = Normalise(email);

        var admin = await db.AdminUsers
            .FirstOrDefaultAsync(u => u.Email == normalised, cancellationToken);

        if (admin is null)
            return new(AdminBootstrapOutcome.NotFound, null);

        var password = GeneratePassword();

        admin.PasswordHash = hasher.Hash(password);
        admin.MustChangePassword = true;

        await db.SaveChangesAsync(cancellationToken);

        return new(AdminBootstrapOutcome.PasswordReset, password);
    }

    /// <summary>Matches the normalisation the login path applies.</summary>
    private static string Normalise(string email) => email.Trim().ToLowerInvariant();

    /// <summary>
    /// The same shape <c>LoginCommandValidator</c> demands, because an
    /// address this accepts and the login rejects produces the exact
    /// failure this command exists to prevent: an operator holding a
    /// freshly printed password that the panel will never take, with
    /// nothing on screen explaining why.
    /// </summary>
    private static bool IsAcceptableEmail(string email) =>
        !string.IsNullOrWhiteSpace(email)
        && email.Length <= MaxEmailLength
        && EmailShape.IsMatch(email);

    /// <summary>Matches the column and the login validator, both 200.</summary>
    private const int MaxEmailLength = 200;

    /// <summary>
    /// FluentValidation's default <c>EmailAddress()</c> rule is
    /// deliberately permissive — it asks for one "@" with something on
    /// either side and no whitespace. Copied rather than tightened: a
    /// command stricter than the login would reject addresses that work.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex EmailShape =
        new(@"^[^@\s]+@[^@\s]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string GeneratePassword()
    {
        var chars = new char[PasswordLength];

        for (var i = 0; i < chars.Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];

        return new string(chars);
    }
}
