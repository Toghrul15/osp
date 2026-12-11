namespace MyApp.Core.Enums;

public enum PaymentMethod
{
    /// <summary>Paid in cash to the courier; the order becomes Paid when it is Delivered.</summary>
    CashOnDelivery,

    /// <summary>Paid online by card through Stripe Checkout before the order is processed.</summary>
    Card
}
