using System.Security.Cryptography;
using System.Text;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace GloryCafe.API.Hubs;

/// <summary>
/// The customer's side of real-time. Anonymous, because a customer has
/// no account and never will (D-005) — holding the order's public token
/// is the whole of the authorisation, exactly as it is for
/// <c>GET /api/orders/{token}</c>.
///
/// Separate from <see cref="OrdersHub"/> rather than a second role on
/// it. That hub broadcasts to <c>Clients.All</c> with customer names in
/// the payload; letting anonymous connections onto it would be one
/// missing <c>[Authorize]</c> away from handing the public the order
/// book. Two hubs cannot make that mistake. (GC-007 · C9)
/// </summary>
[AllowAnonymous]
public class OrderStatusHub : Hub
{
    public const string Path = "/hubs/order-status";
    public const string StatusChangedEvent = "orderStatusChanged";

    /// <summary>
    /// A legitimate client subscribes exactly once per connection. The
    /// allowance is larger only to absorb a retry.
    ///
    /// It exists because <b>the ASP.NET rate limiter does not see hub
    /// invocations</b> — it runs on HTTP requests, and once the socket is
    /// open a client can call methods on it as fast as it likes. Without
    /// a cap this method is a free token oracle at wire speed, which is
    /// precisely what the "orders" rate-limit policy exists to deny on
    /// the REST endpoint.
    ///
    /// With the cap, guessing costs a new WebSocket handshake every few
    /// attempts — and the handshake *is* an HTTP request, so it lands
    /// back under the global limiter. Against 128 bits of token that is
    /// not a race anyone finishes.
    /// </summary>
    private const int MaxSubscribeAttemptsPerConnection = 3;

    private const string AttemptsKey = "subscribe-attempts";

    private readonly IApplicationDbContext _db;

    public OrderStatusHub(IApplicationDbContext db) => _db = db;

    /// <summary>
    /// Joins the caller to the channel for one order and hands back that
    /// order's status as of right now.
    ///
    /// The status comes back rather than being left to the page's own
    /// fetch because the two race: an order that becomes Ready between
    /// the HTTP read and this subscription would otherwise leave the
    /// customer looking at a stale word forever, with no further event
    /// coming to correct it.
    /// </summary>
    /// <returns>The current status, or null if no order matches.</returns>
    /// <remarks>
    /// The token arrives as a method argument rather than in the URL, so
    /// none of it reaches the request log — <c>SensitiveUrlRedactor</c>
    /// works on paths and query strings and would never have seen it.
    ///
    /// That is not the same as "it can never be logged". SignalR writes
    /// the whole invocation, arguments included, at <b>Debug</b>. Serilog
    /// pins <c>Microsoft.AspNetCore</c> to Warning
    /// (<c>ObservabilitySetup</c>), so today it does not — but anyone who
    /// lowers that level to chase a bug is also turning on token logging,
    /// and will not be told.
    /// </remarks>
    public async Task<OrderStatusSnapshot?> Subscribe(string token)
    {
        if (!RegisterAttempt())
        {
            // Abort rather than throw: a caller that has burned its
            // attempts is not having a bad day, it is enumerating.
            Context.Abort();
            return null;
        }

        if (string.IsNullOrWhiteSpace(token))
            return null;

        var status = await _db.Orders
            .AsNoTracking()
            .Where(o => o.PublicToken == token)
            .Select(o => (OrderStatus?)o.Status)
            .FirstOrDefaultAsync(Context.ConnectionAborted);

        if (status is null)
            return null;

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(token), Context.ConnectionAborted);

        return new OrderStatusSnapshot(status.Value);
    }

    /// <summary>
    /// The group a given order's updates are published to.
    ///
    /// It is the SHA-256 of the token, not the token. Group names are
    /// plain strings that SignalR keeps in memory and that any future
    /// diagnostic could print, and this project already goes out of its
    /// way to keep this particular string out of logs, Sentry events and
    /// exception messages. Hashing costs nothing and means a leaked group
    /// name is not a leaked capability.
    ///
    /// Both sides — this hub and the notification service — must derive
    /// it the same way, so they derive it here. A rule re-implemented at
    /// two call sites is a rule that eventually disagrees with itself.
    /// </summary>
    public static string GroupFor(string publicToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(publicToken)));

    private bool RegisterAttempt()
    {
        var used = Context.Items.TryGetValue(AttemptsKey, out var value) && value is int i ? i : 0;

        if (used >= MaxSubscribeAttemptsPerConnection)
            return false;

        Context.Items[AttemptsKey] = used + 1;
        return true;
    }
}

/// <summary>
/// What <see cref="OrderStatusHub.Subscribe"/> answers with. A record
/// rather than a bare enum so the shape can gain a field later without
/// breaking every caller.
/// </summary>
public record OrderStatusSnapshot(OrderStatus Status);
