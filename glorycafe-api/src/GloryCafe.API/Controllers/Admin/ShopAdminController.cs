using GloryCafe.Application.Admin.Shop.Commands.SetOrderPause;
using Microsoft.AspNetCore.Mvc;

namespace GloryCafe.API.Controllers.Admin;

[Route("api/admin/shop")]
public class ShopAdminController : AdminControllerBase
{
    /// <summary>
    /// The barista's stop tap. Blocks new orders; everything already
    /// placed carries on through its lifecycle.
    ///
    /// PUT rather than two verbs, because it sets a state rather than
    /// performing an action: pressing pause on an already-paused cafe is
    /// the same state, not a conflict, and a busy person pressing twice
    /// must not meet an error.
    /// </summary>
    [HttpPut("order-pause")]
    [ProducesResponseType(typeof(OrderPauseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<OrderPauseDto>> SetOrderPause(
        [FromBody] SetOrderPauseRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(
            new SetOrderPauseCommand(request.Paused, request.Reason), cancellationToken);

        return Ok(result);
    }
}

/// <param name="Reason">
/// Optional, and shown to customers on the public storefront.
/// </param>
public record SetOrderPauseRequest(bool Paused, string? Reason);
