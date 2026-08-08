namespace GloryCafe.Application.Common.Interfaces;

/// <summary>
/// Mints the unguessable handle a customer uses to look up their own
/// order. Behind an interface so the handler stays testable and so the
/// randomness source is chosen once, in Infrastructure, rather than at
/// each call site. (GC-007 · C10)
/// </summary>
public interface IPublicTokenGenerator
{
    string Generate();
}
