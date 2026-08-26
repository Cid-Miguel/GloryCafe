namespace GloryCafe.Application.Common.Interfaces;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string passwordHash);

    /// <summary>
    /// A real hash, of a value nobody knows, used to spend the same work
    /// on a sign-in for an address that does not exist as on one that
    /// does.
    ///
    /// Without it the login short-circuits before hashing when the email
    /// is unknown, and BCrypt at work factor 12 takes long enough that
    /// the difference is plainly measurable from outside: the response
    /// time answers "does this account exist?" for free.
    ///
    /// It belongs on this interface rather than as a constant at the call
    /// site because only the hasher knows the work factor, and a decoy
    /// hashed at a different cost would restore the very gap it closes.
    /// (GC-007 · S4)
    /// </summary>
    string DecoyHash { get; }
}
