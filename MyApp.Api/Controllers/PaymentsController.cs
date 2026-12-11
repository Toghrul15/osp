using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyApp.BLL.Services;

namespace MyApp.Api.Controllers;

/// <summary>Callbacks from the payment provider (Stripe). Not for the shop's frontend.</summary>
[ApiController]
[Route("api/payments")]
[Produces("application/json")]
public class PaymentsController(IPaymentService paymentService) : ControllerBase
{
    /// <summary>Stripe webhook.</summary>
    /// <remarks>
    /// Stripe calls this when a Checkout payment page is paid or expires. The request is verified with the
    /// `Stripe-Signature` header and `Stripe:WebhookSecret`, so no login is needed. Handled events:
    /// `checkout.session.completed` and `checkout.session.async_payment_succeeded` (order → Paid),
    /// `checkout.session.expired` and `checkout.session.async_payment_failed` (unpaid order → Cancelled).
    /// Locally: `stripe listen --forward-to http://localhost:5127/api/payments/stripe/webhook`.
    /// </remarks>
    /// <response code="200">Event received.</response>
    /// <response code="400">Missing or invalid signature.</response>
    /// <response code="503">The webhook secret is not configured.</response>
    [AllowAnonymous]
    [HttpPost("stripe/webhook")]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> StripeWebhook(CancellationToken cancellationToken)
    {
        // The signature is computed over the exact bytes Stripe sent, so read the raw body.
        using var reader = new StreamReader(Request.Body);
        var json = await reader.ReadToEndAsync(cancellationToken);

        await paymentService.HandleWebhookAsync(json, Request.Headers["Stripe-Signature"], cancellationToken);
        return Ok();
    }
}
