namespace MyApp.BLL.Options;

/// <summary>Stripe settings (section "Stripe"). The keys are secrets: keep them in user secrets.</summary>
public class StripeOptions
{
    public const string SectionName = "Stripe";

    /// <summary>Secret API key: sk_test_… in test mode, sk_live_… for real payments.</summary>
    public string SecretKey { get; set; } = string.Empty;

    /// <summary>Signing secret of the webhook endpoint (whsec_…), from the Stripe dashboard or `stripe listen`.</summary>
    public string WebhookSecret { get; set; } = string.Empty;

    /// <summary>Three-letter ISO currency code, lower case. Prices in the shop are in this currency.</summary>
    public string Currency { get; set; } = "usd";

    /// <summary>Where the frontend runs; Stripe sends the customer back to {FrontendBaseUrl}/order.html.</summary>
    public string FrontendBaseUrl { get; set; } = "http://127.0.0.1:5500";

    /// <summary>How long a Stripe payment page stays valid (Stripe allows 30 minutes to 24 hours).</summary>
    public int SessionExpiresMinutes { get; set; } = 30;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);
}
