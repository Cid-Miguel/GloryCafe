using GloryCafe.Application.Shop.Queries.GetShopStatus;
using Microsoft.AspNetCore.Mvc;

namespace GloryCafe.API.Controllers;

public class ShopController : ApiControllerBase
{
    /// <summary>
    /// Whether the cafe is trading right now, in its own timezone.
    /// Anonymous: it is the same information printed on the door.
    /// </summary>
    [HttpGet("status")]
    [ProducesResponseType(typeof(ShopStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ShopStatusDto>> Status(CancellationToken cancellationToken)
        => Ok(await Mediator.Send(new GetShopStatusQuery(), cancellationToken));
}
