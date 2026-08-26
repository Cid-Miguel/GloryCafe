using GloryCafe.Application.Common.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Application.Admin.Shop.Commands.SetOrderPause;

public class SetOrderPauseCommandHandler
    : IRequestHandler<SetOrderPauseCommand, OrderPauseDto>
{
    private readonly IShopAvailability _availability;
    private readonly ILogger<SetOrderPauseCommandHandler> _logger;

    public SetOrderPauseCommandHandler(
        IShopAvailability availability,
        ILogger<SetOrderPauseCommandHandler> logger)
    {
        _availability = availability;
        _logger = logger;
    }

    public async Task<OrderPauseDto> Handle(
        SetOrderPauseCommand request,
        CancellationToken cancellationToken)
    {
        var state = await _availability.SetAsync(
            request.Paused, request.Reason, cancellationToken);

        // Logged at Information because "why did we take no orders between
        // 8 and 11?" is a question someone will ask afterwards, and the
        // answer is otherwise nowhere. The reason text is public by
        // definition, so there is nothing to redact.
        _logger.LogInformation(
            "Online ordering {PauseState}. Reason: {PauseReason}",
            state.IsPaused ? "paused" : "resumed",
            state.Reason ?? "(none given)");

        return new OrderPauseDto(state.IsPaused, state.Reason, state.Since);
    }
}
