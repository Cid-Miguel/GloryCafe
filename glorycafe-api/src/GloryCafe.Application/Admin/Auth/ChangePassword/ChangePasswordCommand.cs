using MediatR;

namespace GloryCafe.Application.Admin.Auth.ChangePassword;

public record ChangePasswordCommand(
    string CurrentPassword,
    string NewPassword,
    string ConfirmPassword) : IRequest<ChangePasswordResult>;

/// <summary>
/// Mirrors <c>LoginResult</c>: rotating the password invalidates the
/// session's authorization state (the old token still carries
/// <c>must_change_password=true</c> and admin endpoints reject it), so
/// the handler issues a fresh token in the same round-trip instead of
/// forcing a re-login. (GC-007 · S1)
/// </summary>
public record ChangePasswordResult(
    string AccessToken,
    DateTime ExpiresAtUtc,
    string DisplayName,
    bool MustChangePassword);
