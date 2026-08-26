using GloryCafe.Application.Common.Interfaces;

namespace GloryCafe.Infrastructure.Auth;

public class BcryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 12;

    /// <summary>
    /// Generated once per process from a random value, so it is a hash of
    /// a password that has never existed anywhere. Computed eagerly: this
    /// is a singleton, and paying ~250ms here keeps the first unknown-email
    /// sign-in from being the one request that stands out.
    /// </summary>
    private readonly string _decoyHash =
        BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N"), WorkFactor);

    public string DecoyHash => _decoyHash;

    public string Hash(string password)
        => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

    public bool Verify(string password, string passwordHash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, passwordHash);
        }
        catch
        {
            return false;
        }
    }
}
