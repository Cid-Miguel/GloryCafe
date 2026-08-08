using GloryCafe.Domain.Common;
using GloryCafe.Domain.Enums;

namespace GloryCafe.Domain.Entities;

public class Order : BaseEntity
{
    public string CustomerFirstName { get; set; } = null!;
    public string CustomerLastName { get; set; } = null!;
    public string? CustomerPhone { get; set; }
    public string? CustomerEmail { get; set; }

    public DateTime EstimatedPickupTime { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public decimal TotalAmount { get; set; }

    public DateOnly OrderDate { get; set; }
    public int DailyOrderNumber { get; set; }

    /// <summary>
    /// Unguessable handle the customer uses to look their order up
    /// without authenticating. The daily order number is what a barista
    /// shouts, so it is far too guessable to address an order by — this
    /// is the capability, and holding it is the only authorisation the
    /// lookup requires. (GC-007 · C10)
    /// </summary>
    public string PublicToken { get; set; } = null!;

    public string? StripePaymentIntentId { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();

    /// <summary>
    /// The order lifecycle: Pending → Preparing → Ready → Completed.
    ///
    /// This lives on the entity rather than inside a handler because it
    /// is about to gain call sites. Stripe adds three
    /// (AwaitingPayment → Paid, → Refunded, → Expired), and a rule that
    /// each of them re-implements is a rule that will disagree with
    /// itself. See docs/DECISIONS.md — this is the one place the anemic
    /// domain model was judged to actually bite. (GC-007 · 1C)
    /// </summary>
    private static readonly IReadOnlyDictionary<OrderStatus, OrderStatus[]> AllowedTransitions =
        new Dictionary<OrderStatus, OrderStatus[]>
        {
            [OrderStatus.Pending] = [OrderStatus.Preparing],
            [OrderStatus.Preparing] = [OrderStatus.Ready],
            [OrderStatus.Ready] = [OrderStatus.Completed],
            [OrderStatus.Completed] = [],
            // Unreachable until payments exist; listed so the table
            // describes the whole enum rather than silently omitting it.
            [OrderStatus.Paid] = [],
        };

    public bool CanTransitionTo(OrderStatus next) =>
        AllowedTransitions.TryGetValue(Status, out var allowed) && allowed.Contains(next);

    /// <summary>
    /// Moves the order forward, or throws if the move is not legal from
    /// the current status. Callers translate the exception to their own
    /// transport concern — the entity does not know about HTTP.
    /// </summary>
    public void TransitionTo(OrderStatus next)
    {
        if (!CanTransitionTo(next))
            throw new InvalidOrderTransitionException(Id, Status, next);

        Status = next;
    }
}

/// <summary>
/// Thrown when a caller tries to move an order along an edge the
/// lifecycle does not have.
/// </summary>
public class InvalidOrderTransitionException : Exception
{
    public InvalidOrderTransitionException(int orderId, OrderStatus from, OrderStatus to)
        : base($"Cannot transition order {orderId} from {from} to {to}.")
    {
        OrderId = orderId;
        From = from;
        To = to;
    }

    public int OrderId { get; }

    public OrderStatus From { get; }

    public OrderStatus To { get; }
}
