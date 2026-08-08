using GloryCafe.Application.Common.Email;
using GloryCafe.Application.Common.Interfaces;
using GloryCafe.Application.Common.Logging;
using GloryCafe.Application.Common.Notifications;
using GloryCafe.Domain.Entities;
using GloryCafe.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace GloryCafe.Application.Orders.Commands.CreateOrder;

public class CreateOrderCommandHandler
    : IRequestHandler<CreateOrderCommand, CreateOrderResult>
{
    private readonly IApplicationDbContext _db;
    private readonly IClock _clock;
    private readonly IOrderNumberAllocator _orderNumbers;
    private readonly IPublicTokenGenerator _publicTokens;
    private readonly IOrderNotificationService _notifications;
    private readonly IEmailSender _emailSender;
    private readonly OrderConfirmationEmailBuilder _emailBuilder;
    private readonly ILogger<CreateOrderCommandHandler> _logger;

    public CreateOrderCommandHandler(
        IApplicationDbContext db,
        IClock clock,
        IOrderNumberAllocator orderNumbers,
        IPublicTokenGenerator publicTokens,
        IOrderNotificationService notifications,
        IEmailSender emailSender,
        OrderConfirmationEmailBuilder emailBuilder,
        ILogger<CreateOrderCommandHandler> logger)
    {
        _db = db;
        _clock = clock;
        _orderNumbers = orderNumbers;
        _publicTokens = publicTokens;
        _notifications = notifications;
        _emailSender = emailSender;
        _emailBuilder = emailBuilder;
        _logger = logger;
    }

    public async Task<CreateOrderResult> Handle(
        CreateOrderCommand request,
        CancellationToken cancellationToken)
    {
        var products = await LoadProductsAsync(request, cancellationToken);

        var pricedOrder = OrderPricing.Calculate(request.Items, products);

        var order = await PersistOrderAsync(request, pricedOrder, cancellationToken);

        await TryNotifyOrderCreatedAsync(order, cancellationToken);

        await TrySendConfirmationEmailAsync(order, cancellationToken);

        return new CreateOrderResult(
            order.Id,
            order.OrderDate,
            order.DailyOrderNumber,
            order.TotalAmount,
            order.PublicToken);
    }

    /// <summary>
    /// Pushes the real-time notification best-effort. The order is already
    /// committed, so a SignalR failure must not surface as an error to the
    /// customer — that would invite a retry and a duplicate order.
    /// (GC-007 · C1)
    /// </summary>
    private async Task TryNotifyOrderCreatedAsync(Order order, CancellationToken cancellationToken)
    {
        try
        {
            await _notifications.NotifyOrderCreatedAsync(
                new OrderCreatedNotification(
                    order.Id,
                    order.OrderDate,
                    order.DailyOrderNumber,
                    order.CustomerFirstName,
                    order.CustomerLastName,
                    order.TotalAmount,
                    order.Items.Count,
                    order.CreatedAt),
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Order {OrderId} real-time notification failed to send",
                order.Id);
        }
    }

    /// <summary>
    /// Sends the order-confirmation email best-effort. The order is
    /// already committed by the time we get here, so any failure is
    /// logged and swallowed — failing the request would mislead the
    /// customer about whether their order was placed.
    /// </summary>
    private async Task TrySendConfirmationEmailAsync(Order order, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(order.CustomerEmail))
            return;

        try
        {
            var message = _emailBuilder.Build(order);
            await _emailSender.SendAsync(message, cancellationToken);
        }
        catch (Exception ex)
        {
            // Error-level logs are shipped and retained the longest, so the
            // address is masked here too — the order id is what makes the
            // entry actionable. (GC-007 · S8)
            _logger.LogError(
                ex,
                "Order {OrderId} confirmation email failed to send to {Recipient}",
                order.Id,
                Redact.Email(order.CustomerEmail));
        }
    }

    private async Task<IReadOnlyDictionary<int, Product>> LoadProductsAsync(
        CreateOrderCommand request,
        CancellationToken cancellationToken)
    {
        var requestedIds = request.Items
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();

        return await _db.Products
            .Where(p => requestedIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
    }

    private async Task<Order> PersistOrderAsync(
        CreateOrderCommand request,
        PricedOrder pricedOrder,
        CancellationToken cancellationToken)
    {
        // The execution strategy retries on transient connection errors. The
        // advisory lock + insert must run as a single transaction inside the
        // strategy so retries replay both steps consistently.
        var strategy = _db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using IDbContextTransaction transaction =
                await _db.Database.BeginTransactionAsync(cancellationToken);

            var orderDate = _clock.TodayInBusinessTimeZone;
            var dailyNumber = await _orderNumbers.AllocateAsync(orderDate, cancellationToken);

            var order = BuildOrder(request, pricedOrder, orderDate, dailyNumber);

            _db.Orders.Add(order);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return order;
        });
    }

    private Order BuildOrder(
        CreateOrderCommand request,
        PricedOrder pricedOrder,
        DateOnly orderDate,
        int dailyNumber)
    {
        var createdAt = _clock.UtcNow;

        var order = new Order
        {
            CustomerFirstName = request.CustomerFirstName.Trim(),
            CustomerLastName = request.CustomerLastName.Trim(),
            CustomerPhone = NormalizeOptional(request.CustomerPhone),
            CustomerEmail = NormalizeOptional(request.CustomerEmail)?.ToLowerInvariant(),
            EstimatedPickupTime = request.EstimatedPickupTime.ToUniversalTime(),
            Status = OrderStatus.Pending,
            OrderDate = orderDate,
            DailyOrderNumber = dailyNumber,
            PublicToken = _publicTokens.Generate(),
            CreatedAt = createdAt,
            TotalAmount = pricedOrder.Total,
        };

        foreach (var line in pricedOrder.Lines)
        {
            order.Items.Add(new OrderItem
            {
                ProductId = line.ProductId,
                ProductNameSnapshot = line.ProductNameSnapshot,
                UnitPrice = line.UnitPrice,
                Quantity = line.Quantity,
                CreatedAt = createdAt,
            });
        }

        return order;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
