using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyApp.BLL.DTOs.Orders;
using MyApp.BLL.Exceptions;
using MyApp.BLL.Options;
using MyApp.Core.Entities;
using MyApp.Core.Enums;
using MyApp.DAL.Repositories;
using Stripe;
using Stripe.Checkout;
using PaymentMethod = MyApp.Core.Enums.PaymentMethod;

namespace MyApp.BLL.Services;

/// <summary>
/// Card payments with Stripe Checkout (a payment page hosted by Stripe):
/// 1. <see cref="CreateCheckoutSessionAsync"/> makes a payment page for a card order and returns its URL;
/// 2. the customer pays there and Stripe sends them back to the shop's order page;
/// 3. Stripe calls the webhook (<see cref="HandleWebhookAsync"/>): paid → order Paid; page expired → order cancelled.
/// <see cref="RefreshAsync"/> asks Stripe directly, for when the webhook hasn't arrived (e.g. not set up locally).
/// </summary>
public interface IPaymentService
{
    Task<PaymentSessionDto> CreateCheckoutSessionAsync(int orderId, CancellationToken cancellationToken = default);
    Task<OrderDetailsDto> RefreshAsync(int orderId, CancellationToken cancellationToken = default);
    Task HandleWebhookAsync(string json, string? signatureHeader, CancellationToken cancellationToken = default);
}

public class PaymentService(
    IRepository<Order> orders,
    IOrderService orderService,
    IStripeGateway stripe,
    IOptions<StripeOptions> options,
    ICurrentUserService currentUser,
    ILogger<PaymentService> logger) : IPaymentService
{
    private const string OrderIdKey = "orderId";
    private readonly StripeOptions _options = options.Value;

    public async Task<PaymentSessionDto> CreateCheckoutSessionAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId;
        var order = await orders.Query(tracking: true)
                        .Include(o => o.Items)
                        .Include(o => o.User)
                        .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, cancellationToken)
                    ?? throw new NotFoundException("Order not found.");

        if (order.PaymentMethod != PaymentMethod.Card)
            throw new BadRequestException("This order is paid in cash on delivery.");
        if (order.PaymentStatus != PaymentStatus.Pending)
            throw new BadRequestException("This order has already been paid.");
        if (order.Status != OrderStatus.Pending)
            throw new BadRequestException($"This order is {order.Status.ToString().ToLowerInvariant()} and can't be paid.");

        // Reuse the page we made before while it can still be paid (e.g. the customer pressed Back).
        if (order.StripeSessionId is not null)
        {
            var existing = await stripe.GetCheckoutSessionAsync(order.StripeSessionId, cancellationToken);
            if (existing.Status == "open" && existing.ExpiresAt > DateTime.UtcNow.AddMinutes(2))
                return new PaymentSessionDto(existing.Url, existing.ExpiresAt);
            if (existing.PaymentStatus == "paid")
            {
                await orderService.MarkPaidAsync(order.Id, existing.PaymentIntentId, cancellationToken);
                throw new BadRequestException("This order has already been paid.");
            }
        }

        var sessionOptions = new SessionCreateOptions
        {
            Mode = "payment",
            ClientReferenceId = order.Id.ToString(),
            CustomerEmail = order.User.Email,
            Metadata = new Dictionary<string, string> { [OrderIdKey] = order.Id.ToString() },
            PaymentIntentData = new SessionPaymentIntentDataOptions
            {
                Description = $"Order {order.OrderNumber}",
                Metadata = new Dictionary<string, string> { [OrderIdKey] = order.Id.ToString() }
            },
            LineItems = order.Items.OrderBy(i => i.Id).Select(i => new SessionLineItemOptions
            {
                Quantity = i.Quantity,
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = stripe.Currency,
                    UnitAmount = ToCents(i.UnitPrice),
                    ProductData = new SessionLineItemPriceDataProductDataOptions { Name = i.ProductName }
                }
            }).ToList(),
            SuccessUrl = OrderPageUrl(order.Id, "success"),
            CancelUrl = OrderPageUrl(order.Id, "cancelled"),
            ExpiresAt = DateTime.UtcNow.AddMinutes(Math.Clamp(_options.SessionExpiresMinutes, 30, 24 * 60))
        };

        // The coupon discount becomes a one-off Stripe coupon, so Stripe charges exactly order.Total.
        if (order.DiscountAmount > 0)
        {
            var couponId = await stripe.CreateOneOffCouponAsync(ToCents(order.DiscountAmount),
                order.CouponCode is null ? "Discount" : $"Coupon {order.CouponCode}", cancellationToken);
            sessionOptions.Discounts = [new SessionDiscountOptions { Coupon = couponId }];
        }

        var session = await stripe.CreateCheckoutSessionAsync(sessionOptions, cancellationToken);

        order.StripeSessionId = session.Id;
        await orders.SaveChangesAsync(cancellationToken);

        return new PaymentSessionDto(session.Url, session.ExpiresAt);
    }

    public async Task<OrderDetailsDto> RefreshAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId;
        var order = await orders.Query()
                        .FirstOrDefaultAsync(o => o.Id == orderId && o.UserId == userId, cancellationToken)
                    ?? throw new NotFoundException("Order not found.");

        if (order.PaymentMethod == PaymentMethod.Card && order.PaymentStatus == PaymentStatus.Pending
                                                      && order.StripeSessionId is not null)
        {
            var session = await stripe.GetCheckoutSessionAsync(order.StripeSessionId, cancellationToken);
            if (session.PaymentStatus == "paid")
                await RecordPaymentAsync(order, session, cancellationToken);
        }

        return await orderService.GetMyOrderAsync(orderId, cancellationToken);
    }

    public async Task HandleWebhookAsync(string json, string? signatureHeader, CancellationToken cancellationToken = default)
    {
        var stripeEvent = stripe.ParseWebhookEvent(json, signatureHeader);

        if (stripeEvent.Data.Object is not Session session)
            return; // not a Checkout event we care about

        if (!session.Metadata.TryGetValue(OrderIdKey, out var orderIdText) || !int.TryParse(orderIdText, out var orderId))
        {
            logger.LogWarning("Stripe event {EventId} has no order id", stripeEvent.Id);
            return;
        }

        var order = await orders.Query().FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
        {
            logger.LogWarning("Stripe event {EventId} is for unknown order {OrderId}", stripeEvent.Id, orderId);
            return;
        }

        switch (stripeEvent.Type)
        {
            // For cards, "completed" already means paid; other methods may confirm later (async_payment_succeeded).
            case EventTypes.CheckoutSessionCompleted when session.PaymentStatus == "paid":
            case EventTypes.CheckoutSessionAsyncPaymentSucceeded:
                await RecordPaymentAsync(order, session, cancellationToken);
                break;

            case EventTypes.CheckoutSessionExpired:
            case EventTypes.CheckoutSessionAsyncPaymentFailed:
                await orderService.CancelUnpaidAsync(order.Id, session.Id,
                    "Cancelled automatically: the card payment was not completed.", cancellationToken);
                break;
        }
    }

    private async Task RecordPaymentAsync(Order order, Session session, CancellationToken cancellationToken)
    {
        // Never trust an amount we didn't ask for: Stripe must have charged exactly the order total.
        if (session.AmountTotal != ToCents(order.Total)
            || !string.Equals(session.Currency, stripe.Currency, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError(
                "Stripe session {SessionId} paid {Amount} {Currency}, but order {OrderId} total is {Total}; not marked paid",
                session.Id, session.AmountTotal, session.Currency, order.Id, order.Total);
            throw new ConflictException("The amount paid doesn't match the order total. Please contact support.");
        }

        await orderService.MarkPaidAsync(order.Id, session.PaymentIntentId, cancellationToken);
    }

    private string OrderPageUrl(int orderId, string result) =>
        $"{_options.FrontendBaseUrl.TrimEnd('/')}/order.html?id={orderId}&payment={result}";

    private static long ToCents(decimal amount) => (long)Math.Round(amount * 100m, MidpointRounding.AwayFromZero);
}
