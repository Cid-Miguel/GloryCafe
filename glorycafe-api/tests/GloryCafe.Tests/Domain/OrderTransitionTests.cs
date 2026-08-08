using GloryCafe.Domain.Entities;
using GloryCafe.Domain.Enums;

namespace GloryCafe.Tests.Domain;

/// <summary>
/// The order lifecycle. It had no test at all while it lived in a private
/// dictionary inside one handler — arguably the most business-critical
/// rule in the app. It moves to the entity in 1C because Stripe is about
/// to add three more call sites.
/// </summary>
public class OrderTransitionTests
{
    private static Order OrderIn(OrderStatus status) => new() { Id = 1, Status = status };

    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Ready)]
    [InlineData(OrderStatus.Ready, OrderStatus.Completed)]
    public void The_forward_path_is_allowed(OrderStatus from, OrderStatus to)
    {
        var order = OrderIn(from);

        order.TransitionTo(to);

        Assert.Equal(to, order.Status);
    }

    [Theory]
    [InlineData(OrderStatus.Preparing, OrderStatus.Pending)]
    [InlineData(OrderStatus.Ready, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Completed, OrderStatus.Ready)]
    public void Going_backwards_is_refused(OrderStatus from, OrderStatus to)
    {
        Assert.Throws<InvalidOrderTransitionException>(() => OrderIn(from).TransitionTo(to));
    }

    /// <summary>
    /// A barista cannot mark a drink Ready before it is Preparing, which
    /// is the rule that keeps the board honest during a rush.
    /// </summary>
    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Ready)]
    [InlineData(OrderStatus.Pending, OrderStatus.Completed)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Completed)]
    public void Skipping_a_step_is_refused(OrderStatus from, OrderStatus to)
    {
        Assert.Throws<InvalidOrderTransitionException>(() => OrderIn(from).TransitionTo(to));
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Preparing)]
    [InlineData(OrderStatus.Ready)]
    [InlineData(OrderStatus.Completed)]
    public void Transitioning_to_the_current_status_is_refused(OrderStatus status)
    {
        Assert.Throws<InvalidOrderTransitionException>(() => OrderIn(status).TransitionTo(status));
    }

    [Fact]
    public void Completed_is_terminal()
    {
        var order = OrderIn(OrderStatus.Completed);

        foreach (var status in Enum.GetValues<OrderStatus>())
            Assert.False(order.CanTransitionTo(status));
    }

    /// <summary>
    /// Paid exists in the enum but nothing can reach or leave it until
    /// payments are built. Pinning that here means Stripe has to change
    /// this test deliberately rather than discover the gap at runtime.
    /// </summary>
    [Fact]
    public void Paid_is_unreachable_until_payments_exist()
    {
        foreach (var status in Enum.GetValues<OrderStatus>())
            Assert.False(OrderIn(status).CanTransitionTo(OrderStatus.Paid));

        var paid = OrderIn(OrderStatus.Paid);
        foreach (var status in Enum.GetValues<OrderStatus>())
            Assert.False(paid.CanTransitionTo(status));
    }

    [Fact]
    public void A_refused_transition_leaves_the_status_untouched()
    {
        var order = OrderIn(OrderStatus.Pending);

        Assert.Throws<InvalidOrderTransitionException>(
            () => order.TransitionTo(OrderStatus.Completed));

        Assert.Equal(OrderStatus.Pending, order.Status);
    }

    [Fact]
    public void The_exception_names_both_ends_of_the_refused_move()
    {
        var exception = Assert.Throws<InvalidOrderTransitionException>(
            () => OrderIn(OrderStatus.Pending).TransitionTo(OrderStatus.Completed));

        Assert.Equal(OrderStatus.Pending, exception.From);
        Assert.Equal(OrderStatus.Completed, exception.To);
        Assert.Equal(1, exception.OrderId);
    }
}
