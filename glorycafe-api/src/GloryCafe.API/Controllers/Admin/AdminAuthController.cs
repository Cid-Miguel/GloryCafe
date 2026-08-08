using GloryCafe.Application.Admin.Auth.ChangePassword;
using GloryCafe.Application.Admin.Auth.Login;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GloryCafe.API.Controllers.Admin;

[Route("api/admin/auth")]
public class AdminAuthController : ApiControllerBase
{
    [HttpPost("login")]
    [EnableRateLimiting("login")]
    [ProducesResponseType(typeof(LoginResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResult>> Login(
        [FromBody] LoginCommand command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);
        return Ok(result);
    }

    /// <summary>
    /// Authenticated admin rotates their password. Used both for the
    /// forced first-login change (MustChangePassword=true) and for any
    /// voluntary rotation later. Requires the current password to be
    /// re-supplied even though the JWT is valid. Returns a fresh token:
    /// the presented one still carries must_change_password=true and is
    /// rejected by every other admin endpoint. Deliberately NOT behind
    /// AdminControllerBase's RequireRotatedPassword filter — this is the
    /// one admin action a temporary-password token may perform.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme, Roles = "Admin")]
    [ProducesResponseType(typeof(ChangePasswordResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ChangePasswordResult>> ChangePassword(
        [FromBody] ChangePasswordCommand command,
        CancellationToken cancellationToken)
    {
        var result = await Mediator.Send(command, cancellationToken);
        return Ok(result);
    }
}
