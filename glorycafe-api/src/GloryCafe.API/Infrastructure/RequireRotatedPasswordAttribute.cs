using GloryCafe.Application.Common.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GloryCafe.API.Infrastructure;

/// <summary>
/// Rejects authenticated requests whose JWT still carries
/// <c>must_change_password=true</c> with a 403, so an admin on the
/// seeded/temporary password cannot drive any admin endpoint via raw
/// HTTP. Applied on <see cref="Controllers.Admin.AdminControllerBase"/>;
/// the change-password endpoint lives outside that base class and stays
/// reachable. (GC-007 · S1)
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireRotatedPasswordAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var mustChange = context.HttpContext.User
            .FindFirst(AuthClaims.MustChangePassword)?.Value;

        // Tokens issued before this claim existed carry no value; they
        // expire within the hour, and blocking them would lock every
        // already-logged-in admin out of the dashboard mid-shift. Only
        // an explicit "true" is rejected.
        if (!string.Equals(mustChange, "true", StringComparison.OrdinalIgnoreCase))
            return;

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Password change required",
            Detail = "The temporary password must be changed before using admin endpoints.",
            Type = "https://httpstatuses.io/403",
            Instance = context.HttpContext.Request.Path,
        })
        {
            StatusCode = StatusCodes.Status403Forbidden,
        };
    }
}
