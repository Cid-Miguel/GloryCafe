namespace GloryCafe.Application.Common.Exceptions;

/// <summary>
/// Too many failed sign-ins; the account refuses even the right password
/// for a while.
///
/// <b>This message tells the caller the account exists</b>, which
/// <see cref="InvalidCredentialsException"/> deliberately does not. The
/// trade is made on purpose and is worth stating:
///
/// There is one administrator, and their address is the business's own —
/// effectively public, and guessable by anyone who can read the website.
/// So the enumeration this leaks is close to worthless. On the other
/// side, an owner who types the correct password at 5:40am and is told
/// "invalid email or password" will conclude the system is broken, and
/// the next thing they do is reset a password that was never wrong.
///
/// If a second administrator is ever added — or the address stops being
/// public — this is the decision to revisit.
/// </summary>
public class AccountLockedException : Exception
{
    public AccountLockedException(DateTime lockedUntilUtc, int minutesRemaining)
        : base(
            $"Too many failed sign-in attempts. Try again in about " +
            $"{minutesRemaining} minute{(minutesRemaining == 1 ? "" : "s")}.")
    {
        LockedUntilUtc = lockedUntilUtc;
    }

    public DateTime LockedUntilUtc { get; }
}
