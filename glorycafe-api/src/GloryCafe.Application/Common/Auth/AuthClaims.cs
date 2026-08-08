namespace GloryCafe.Application.Common.Auth;

/// <summary>
/// Custom JWT claim names shared between the token generator
/// (Infrastructure) and the authorization filters (API). The API keeps
/// <c>MapInboundClaims = false</c>, so these names travel through the
/// pipeline exactly as issued.
/// </summary>
public static class AuthClaims
{
    /// <summary>
    /// "true" while the admin is still on the seeded/temporary password.
    /// Admin endpoints reject the token until the password is rotated,
    /// so the gate holds even against raw HTTP clients that never load
    /// the React guard. (GC-007 · S1)
    /// </summary>
    public const string MustChangePassword = "must_change_password";
}
