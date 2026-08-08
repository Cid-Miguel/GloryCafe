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
}
