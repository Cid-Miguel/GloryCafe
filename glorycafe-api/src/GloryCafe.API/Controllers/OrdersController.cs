using GloryCafe.API.Infrastructure;
using GloryCafe.Application.Orders.Commands.CreateOrder;
using GloryCafe.Application.Orders.Queries.GetOrderByPublicToken;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GloryCafe.API.Controllers;

public class OrdersController : ApiControllerBase
{
    [HttpPost]
    [EnableRateLimiting("orders")]
    [IdempotencyKeyFilter]
    [ProducesResponseType(typeof(CreateOrderResult), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateOrderResult>> Create(
        [FromBody] CreateOrderCommand command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);

        // Location now points at a real, fetchable resource. It used to
        // name this POST action, which meant an order could not be looked
        // up at all once the response was gone. (GC-007 · C10)
        return CreatedAtAction(
            nameof(GetByPublicToken),
            new { token = result.PublicToken },
            result);
    }

    /// <summary>
    /// Anonymous order lookup by the unguessable token handed out at
    /// checkout. This is what lets a confirmation page survive a refresh
    /// or a shared link; before it, the order number lived only in
    /// router state and vanished on F5.
    ///
    /// Anonymous by design — holding the token IS the authorisation — so
    /// the response carries no phone, email or surname, and the endpoint
    /// sits behind the orders rate-limit policy to make token guessing
    /// expensive.
    /// </summary>
    [HttpGet("{token}")]
    [EnableRateLimiting("orders")]
    [ProducesResponseType(typeof(PublicOrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PublicOrderDto>> GetByPublicToken(
        string token,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(
            new GetOrderByPublicTokenQuery(token), cancellationToken);

        return Ok(result);
    }
}
