using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Entities;
using GloryCafe.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.Infrastructure.Shop;

/// <summary>
/// Reads and writes the single <c>shop_settings</c> row.
///
/// <b>No cache.</b> Every order validation and every status poll costs one
/// primary-key lookup of one row, and this is a cafe: on a busy morning
/// that is a handful of reads a second. A cache here would buy nothing
/// measurable and would introduce the one bug this feature cannot afford
/// — a barista pressing pause and orders continuing to arrive because an
/// entry had not expired yet.
/// </summary>
public class ShopAvailability : IShopAvailability
{
    private readonly IApplicationDbContext _db;
    private readonly IClock _clock;

    public ShopAvailability(IApplicationDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<OrderPauseState> GetAsync(CancellationToken cancellationToken = default)
    {
        var row = await _db.ShopSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == ShopSettingsConfiguration.SingletonId, cancellationToken);

        // A missing row reads as "running". The migration seeds it, but a
        // database restored from a partial dump must fail OPEN here: the
        // alternative is a cafe that cannot take orders and cannot be told
        // why, which is worse than one that takes them.
        return row is null
            ? OrderPauseState.Running()
            : new OrderPauseState(row.OrdersPaused, row.PausedReason, row.PausedAt);
    }

    public async Task<OrderPauseState> SetAsync(
        bool paused,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var row = await _db.ShopSettings
            .FirstOrDefaultAsync(s => s.Id == ShopSettingsConfiguration.SingletonId, cancellationToken);

        if (row is null)
        {
            row = new ShopSettings
            {
                Id = ShopSettingsConfiguration.SingletonId,
                CreatedAt = _clock.UtcNow,
            };
            _db.ShopSettings.Add(row);
        }

        row.OrdersPaused = paused;

        // Resuming clears both, so a later pause cannot inherit the reason
        // and the timestamp of the previous one — which would have the
        // banner announce "back in 20 minutes" from an hour ago.
        row.PausedReason = paused ? Normalize(reason) : null;
        row.PausedAt = paused ? (row.PausedAt ?? _clock.UtcNow) : null;

        await _db.SaveChangesAsync(cancellationToken);

        return new OrderPauseState(row.OrdersPaused, row.PausedReason, row.PausedAt);
    }

    private static string? Normalize(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
}
