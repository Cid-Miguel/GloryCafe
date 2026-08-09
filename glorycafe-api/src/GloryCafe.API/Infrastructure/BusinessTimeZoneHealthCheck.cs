using GloryCafe.Application.Common.Interfaces;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GloryCafe.API.Infrastructure;

/// <summary>
/// Asserts the cafe's timezone resolves on this machine.
/// <para>
/// The database check alone was not enough. A runtime image without
/// tzdata starts fine, connects to PostgreSQL fine, and reports Healthy
/// while <see cref="IClock"/> throws on every call — so orders, pickup
/// windows and confirmation emails all fail while the platform keeps
/// routing traffic to the instance. This turns that into a deployment
/// that never goes green.
/// </para>
/// </summary>
public class BusinessTimeZoneHealthCheck : IHealthCheck
{
    private readonly IClock _clock;

    public BusinessTimeZoneHealthCheck(IClock clock)
    {
        _clock = clock;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            _ = _clock.TodayInBusinessTimeZone;
            return Task.FromResult(HealthCheckResult.Healthy());
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy(
                "The business timezone could not be resolved. On Linux this usually means the " +
                "image has no tzdata; use a runtime image that includes it.",
                ex));
        }
    }
}
