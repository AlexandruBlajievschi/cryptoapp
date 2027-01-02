namespace backend.Features.Billing;

public sealed class SubscriptionReconciliationOptions
{
    public bool Enabled { get; set; }
    public TimeSpan Interval { get; set; }
    public int BatchSize { get; set; }
    public TimeSpan Spacing { get; set; }
}
