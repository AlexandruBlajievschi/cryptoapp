namespace backend.Features.Billing.Entities;

public sealed class BillingSubscription
{
    public Guid Id { get; set; }
    public required string UserId { get; init; }
    public required string StripeCustomerId { get; init; }
    public required string StripeSubscriptionId { get; init; }
    public required string StripePriceId { get; set; }
    public required string Status { get; set; }
    public DateTimeOffset? CurrentPeriodEndUtc { get; set; }
    public bool CancelAtPeriodEnd { get; set; }
    public DateTimeOffset CreatedAtUtc { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
