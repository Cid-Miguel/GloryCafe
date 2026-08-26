using FluentValidation.Results;

namespace GloryCafe.Application.Common.Exceptions;

public class ValidationException : Exception
{
    public IDictionary<string, string[]> Errors { get; }

    public ValidationException()
        : base("One or more validation failures have occurred.")
    {
        Errors = new Dictionary<string, string[]>();
    }

    /// <summary>
    /// Where a failure that belongs to no single field lands.
    ///
    /// FluentValidation gives a whole-object rule — <c>RuleFor(x => x)</c>
    /// — an <b>empty</b> property name, and an empty key is not something
    /// a client can address: it serialises as <c>"": [...]</c>, which no
    /// form is going to look up. The message then exists in the response
    /// and is invisible on screen, which is the worst of both.
    ///
    /// So form-level failures get a name the client can render. Rules that
    /// name themselves with <c>WithName</c> are unaffected.
    /// </summary>
    public const string FormLevelKey = "_";

    public ValidationException(IEnumerable<ValidationFailure> failures)
        : this()
    {
        Errors = failures
            .GroupBy(
                f => string.IsNullOrEmpty(f.PropertyName) ? FormLevelKey : f.PropertyName,
                f => f.ErrorMessage)
            .ToDictionary(g => g.Key, g => g.ToArray());
    }

    public ValidationException(IDictionary<string, string[]> errors)
        : this()
    {
        Errors = errors;
    }
}
