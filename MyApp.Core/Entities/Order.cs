using MyApp.Core.Enums;

namespace MyApp.Core.Entities;

public class Order : BaseEntity
{
    public string OrderNumber { get; set; } = string.Empty;

    public string UserId { get; set; } = string.Empty;
    public AppUser User { get; set; } = null!;

    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending;
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CashOnDelivery;

    /// <summary>The latest Stripe Checkout Session created for this order (card payments only).</summary>
    public string? StripeSessionId { get; set; }

    /// <summary>The Stripe PaymentIntent that paid the order; needed to refund it.</summary>
    public string? StripePaymentIntentId { get; set; }

    public DateTime? PaidAt { get; set; }

    public ShippingAddress ShippingAddress { get; set; } = new();

    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal Total { get; set; }

    public int? CouponId { get; set; }
    public Coupon? Coupon { get; set; }
    public string? CouponCode { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    public ICollection<OrderStatusHistory> StatusHistory { get; set; } = new List<OrderStatusHistory>();
}
