namespace GloryCafe.Application.Common.Auth;

/// <summary>
/// How hard the admin login makes password guessing.
///
/// This is the second half of the defence, not the first: the rate
/// limiter already caps the endpoint at 5 attempts a minute per IP. What
/// that cannot do is stop a slow, distributed run against one account —
/// a handful of tries an hour from a different address each time never
/// trips it. The lockout counts the account, not the caller.
/// (GC-007 · S4)
/// </summary>
public class LoginSecuritySettings
{
    public const string SectionName = "Auth:Login";

    /// <summary>
    /// Consecutive failures before the account locks. Ten, not five: the
    /// person on the other end is usually the owner mistyping on a phone
    /// at 5am, and locking them out of their own shop is a worse outcome
    /// than the marginal guesses this allows.
    /// </summary>
    public int MaxFailedAttempts { get; set; } = 10;

    /// <summary>
    /// How long the lock lasts. Short enough that the owner can wait it
    /// out rather than call someone; long enough that grinding through
    /// passwords in blocks of ten is hopeless.
    /// </summary>
    public int LockoutMinutes { get; set; } = 15;
}
