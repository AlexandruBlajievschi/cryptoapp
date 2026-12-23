namespace backend.Features.Billing.Entities;

public sealed class CheckoutAttempt
{
    public required string UserId { get; init; }
    public Guid IdempotencyKey { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public string? SessionId { get; set; }
}
