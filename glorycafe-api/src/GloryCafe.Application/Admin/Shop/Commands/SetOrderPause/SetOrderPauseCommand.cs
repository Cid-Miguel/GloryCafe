using MediatR;

namespace GloryCafe.Application.Admin.Shop.Commands.SetOrderPause;

/// <summary>
/// Stops or resumes online ordering.
///
/// Expressed as "set it to this state" rather than as pause/resume verbs
/// because it is then idempotent: a barista jabbing the button twice in a
/// rush gets the state they asked for, not a conflict.
/// </summary>
public record SetOrderPauseCommand(bool Paused, string? Reason) : IRequest<OrderPauseDto>;

public record OrderPauseDto(bool OrdersPaused, string? PauseReason, DateTime? PausedAt);
