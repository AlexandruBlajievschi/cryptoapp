namespace backend.Features.Billing.Entities;

public sealed class ProcessedStripeEvent
{
    public required string EventId { get; init; }
    public required string EventType { get; init; }
    public DateTimeOffset ProcessedAtUtc { get; init; }
}
