using System.Diagnostics;

namespace backend.Features.Billing;

internal static class BillingLog
{
    // Only the verifier's supported event types may reach this field.
    public static void Webhook(ILogger logger, string outcome, string? eventType = null)
    {
        var level = outcome switch
        {
            "Processed" or "Ignored" or "Duplicate" or "Cancelled" => LogLevel.Information,
            "PersistenceFailed" or "UnexpectedFailure" => LogLevel.Error,
            _ => LogLevel.Warning
        };
        logger.Log(level, new EventId(4006, "BillingWebhook"),
            "BillingWebhook EventType={EventType} Outcome={Outcome} TraceId={TraceId}",
            eventType, outcome, Activity.Current?.TraceId);
    }

    public static void Sync(ILogger logger, string? previous, string current, bool cancelAtPeriodEnd, string outcome) =>
        logger.LogInformation(new EventId(4007, "SubscriptionSync"),
            "SubscriptionSync PreviousStatus={PreviousStatus} CurrentStatus={CurrentStatus} " +
            "CancelAtPeriodEnd={CancelAtPeriodEnd} Outcome={Outcome} TraceId={TraceId}",
            SafeStatus(previous), SafeStatus(current), cancelAtPeriodEnd, outcome, Activity.Current?.TraceId);

    private static string SafeStatus(string? status) => status switch
    {
        null => "None",
        "active" or "trialing" or "past_due" or "unpaid" or "canceled" or "paused"
            or "incomplete" or "incomplete_expired" => status,
        _ => "Unknown"
    };
}
