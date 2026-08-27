namespace GloryCafe.Application.Common.Exceptions;

/// <summary>
/// Someone else changed this row between the moment it was read and the
/// moment it was saved.
///
/// Distinct from <see cref="ConflictException"/>, which means "this
/// operation is not legal from the current state". This one means the
/// operation was legal against a version that no longer exists — the
/// caller has to look again before deciding. Both are 409; only the
/// wording tells the user what to do next, and "someone else updated
/// this" is the only advice that helps.
/// </summary>
public class ConcurrencyException : Exception
{
    public ConcurrencyException(string entityName)
        : base($"Someone else changed this {entityName} while you were editing it. " +
               "Reload to see their version before saving again.")
    {
    }
}
