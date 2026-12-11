using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyApp.BLL.Exceptions;
using MyApp.BLL.Options;
using Stripe;
using Stripe.Checkout;

namespace MyApp.BLL.Services;

/// <summary>
/// The only place that talks to Stripe. Kept separate from <see cref="IPaymentService"/> so that both the
/// order service (refunds, expiring sessions) and the payment service can use it without depending on each other.
/// Stripe errors are turned into <see cref="PaymentProviderException"/> (502).
/// </summary>
public interface IStripeGateway
{
    bool IsConfigured { get; }
    string Currency { get; }

    Task<Session> CreateCheckoutSessionAsync(SessionCreateOptions options, CancellationToken cancellationToken = default);
    Task<Session> GetCheckoutSessionAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>Closes an open payment page so it can't be paid any more. Does nothing if it is already closed.</summary>
    Task ExpireCheckoutSessionAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>A one-off Stripe coupon for an order's discount (fixed amount, usable once). Returns its id.</summary>
    Task<string> CreateOneOffCouponAsync(long amountOffInCents, string name, CancellationToken cancellationToken = default);

    /// <summary>Refunds the whole payment.</summary>
    Task RefundAsync(string paymentIntentId, CancellationToken cancellationToken = default);

    /// <summary>Checks the webhook signature and parses the event; throws <see cref="BadRequestException"/> if invalid.</summary>
    Event ParseWebhookEvent(string json, string? signatureHeader);
}

public class StripeGateway(IOptions<StripeOptions> options, ILogger<StripeGateway> logger) : IStripeGateway
{
    private readonly StripeOptions _options = options.Value;
    private StripeClient? _client;

    public bool IsConfigured => _options.IsConfigured;
    public string Currency => _options.Currency.ToLowerInvariant();

    private StripeClient Client
    {
        get
        {
            if (!IsConfigured)
                throw new ServiceUnavailableException(
                    "Card payments are not configured on the server. Set Stripe:SecretKey, or choose cash on delivery.");
            return _client ??= new StripeClient(_options.SecretKey);
        }
    }

    public Task<Session> CreateCheckoutSessionAsync(SessionCreateOptions sessionOptions,
        CancellationToken cancellationToken = default) =>
        CallAsync(() => new SessionService(Client).CreateAsync(sessionOptions, cancellationToken: cancellationToken));

    public Task<Session> GetCheckoutSessionAsync(string sessionId, CancellationToken cancellationToken = default) =>
        CallAsync(() => new SessionService(Client).GetAsync(sessionId, cancellationToken: cancellationToken));

    public async Task ExpireCheckoutSessionAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        try
        {
            var service = new SessionService(Client);
            var session = await service.GetAsync(sessionId, cancellationToken: cancellationToken);
            if (session.Status == "open")
                await service.ExpireAsync(sessionId, cancellationToken: cancellationToken);
        }
        catch (StripeException ex)
        {
            // Not worth failing the cancellation for: an unpaid session expires on its own anyway.
            logger.LogWarning(ex, "Could not expire Stripe session {SessionId}", sessionId);
        }
    }

    public async Task<string> CreateOneOffCouponAsync(long amountOffInCents, string name,
        CancellationToken cancellationToken = default)
    {
        var coupon = await CallAsync(() => new Stripe.CouponService(Client).CreateAsync(new CouponCreateOptions
        {
            AmountOff = amountOffInCents,
            Currency = Currency,
            Duration = "once",
            MaxRedemptions = 1,
            Name = name
        }, cancellationToken: cancellationToken));
        return coupon.Id;
    }

    public Task RefundAsync(string paymentIntentId, CancellationToken cancellationToken = default) =>
        CallAsync(() => new RefundService(Client).CreateAsync(
            new RefundCreateOptions { PaymentIntent = paymentIntentId }, cancellationToken: cancellationToken));

    public Event ParseWebhookEvent(string json, string? signatureHeader)
    {
        if (string.IsNullOrWhiteSpace(_options.WebhookSecret))
            throw new ServiceUnavailableException("The Stripe webhook is not configured. Set Stripe:WebhookSecret.");
        if (string.IsNullOrWhiteSpace(signatureHeader))
            throw new BadRequestException("Missing Stripe-Signature header.");

        try
        {
            // Events may use a newer API version than this library (e.g. from the Stripe CLI);
            // the fields we read are stable, so don't reject them for that.
            return EventUtility.ConstructEvent(json, signatureHeader, _options.WebhookSecret,
                throwOnApiVersionMismatch: false);
        }
        catch (StripeException ex)
        {
            throw new BadRequestException($"Invalid Stripe webhook: {ex.Message}");
        }
    }

    private async Task<T> CallAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (StripeException ex)
        {
            logger.LogError(ex, "Stripe request failed");
            throw new PaymentProviderException($"The payment provider rejected the request: {ex.StripeError?.Message ?? ex.Message}");
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Stripe could not be reached");
            throw new PaymentProviderException("The payment provider could not be reached. Please try again.");
        }
    }
}
