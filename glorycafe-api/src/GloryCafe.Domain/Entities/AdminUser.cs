using GloryCafe.Domain.Common;

namespace GloryCafe.Domain.Entities;

public class AdminUser : BaseEntity
{
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string DisplayName { get; set; } = null!;

    /// <summary>
    /// True for newly seeded admins (so the first interactive login forces
    /// a password change) and after an explicit reset. Cleared by
    /// <c>ChangePasswordCommandHandler</c> on success.
    /// </summary>
    public bool MustChangePassword { get; set; } = true;

    /// <summary>
    /// Consecutive failed sign-ins. Reset to zero by any success, so it
    /// counts a run of failures rather than a lifetime total.
    /// </summary>
    public int FailedLoginAttempts { get; set; }

    /// <summary>
    /// While this is in the future the account refuses even the correct
    /// password. Null whenever the account is not locked.
    /// </summary>
    public DateTime? LockedOutUntil { get; set; }
}
