using MediatR;

namespace GloryCafe.Application.Admin.Products.Commands.SetProductAvailability;

/// <summary>
/// Turns one product on or off, and touches nothing else.
///
/// It exists because the panel's toggle used to call the full update,
/// sending back every field from whatever the browser had cached. That is
/// a read-modify-write across the whole row to change one boolean: two
/// people working at once, or one person with a stale list, and a name or
/// a price silently reverts to an older value. The switch on a list should
/// not be able to do that.
///
/// <b>Deliberately carries no concurrency token.</b> The full update takes
/// one; this does not, because "the last person to press it wins" is the
/// correct answer for a switch. Refusing a toggle with a 409 because
/// somebody edited the description would make the fastest control in the
/// panel the most likely to fail. (GC-007 · C2)
/// </summary>
public record SetProductAvailabilityCommand(int Id, bool IsAvailable) : IRequest<bool>;
