using System.Text.Json;
using backend.Features.Billing;
using backend.Features.Markets;
using backend.Infrastructure.Caching;
using backend.Infrastructure.ExternalApis.AlternativeMe;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Infrastructure.ExternalApis.Stripe;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Parsing;

namespace backend.Infrastructure.Logging;

internal sealed class ProviderEventFormatter : ITextFormatter
{
    private static (int Id, string Name) Identity(LogEvent entry)
    {
        if (entry.Properties.GetValueOrDefault("EventId") is StructureValue identity)
        {
            var id = identity.Properties.FirstOrDefault(p => p.Name == "Id")?.Value;
            var name = identity.Properties.FirstOrDefault(p => p.Name == "Name")?.Value;
            if (id is ScalarValue { Value: int number } && name is ScalarValue { Value: string text })
                return (number, text);
        }
        return (0, "");
    }

    public static bool IsApproved(LogEvent entry)
    {
        if (entry.Properties.GetValueOrDefault("SourceContext") is not ScalarValue { Value: string source })
            return false;

        var marketClient = source == typeof(CoinMarketCapClient).FullName || source == typeof(AlternativeMeClient).FullName;
        return Identity(entry) switch
        {
            (4001, "ProviderAttempt") => marketClient,
            (4002, "ProviderFailure") => marketClient || source == typeof(MarketService).FullName ||
                source == typeof(SentimentService).FullName,
            (4003, "ProviderBlocked") => source == typeof(ProviderCache).FullName || source == typeof(CoinMarketCapClient).FullName,
            (4004, "ProviderCache") => source == typeof(ProviderCache).FullName,
            (4005, "ProviderOperation") => source == typeof(StripeCheckoutClient).FullName ||
                source == typeof(StripePortalClient).FullName || source == typeof(StripeSubscriptionClient).FullName,
            (4006, "BillingWebhook") => source == typeof(BillingService).FullName || source == typeof(BillingController).FullName,
            (4008, "SubscriptionRecovery") => source == typeof(SubscriptionReconciliationService).FullName ||
                source == typeof(SubscriptionReconciliationWorker).FullName,
            (4007, "SubscriptionSync") => source == typeof(BillingService).FullName,
            _ => false
        };
    }

    public void Format(LogEvent entry, TextWriter output)
    {
        var (id, name) = Identity(entry);
        var record = new Dictionary<string, object?>
        {
            ["Timestamp"] = entry.Timestamp.UtcDateTime,
            ["Level"] = entry.Level.ToString(),
            ["EventId"] = id,
            ["EventName"] = name,
            ["TraceId"] = entry.TraceId?.ToString()
        };

        // Only copy explicit template fields. Scopes, free text and exceptions stay out of files.
        foreach (var token in entry.MessageTemplate.Tokens.OfType<PropertyToken>())
        {
            var key = token.PropertyName;
            if (entry.Properties.GetValueOrDefault(key) is not ScalarValue scalar) continue;
            var value = scalar.Value is Provider provider ? provider.ToString() : scalar.Value;
            if (AllowedField(key, value)) record[key] = value;
        }

        output.WriteLine(JsonSerializer.Serialize(record));
    }

    // Reject arbitrary text even when a caller uses a familiar property name.
    private static bool AllowedField(string key, object? value) => key switch
    {
        "Provider" => value is "CoinMarketCap" or "AlternativeMe" or "Stripe",
        "Operation" => value is "Listings" or "Quote" or "Sentiment" or "CheckoutCreate" or "CheckoutGet" or "CheckoutList"
            or "PortalCreate" or "SubscriptionGet",
        "Attempt" or "Checked" or "Updated" or "Unchanged" or "Failed" => value is int,
        "StatusCode" => value is int or null,
        "DurationMs" => value is double duration && double.IsFinite(duration),
        "RemainingSeconds" => value is long,
        "CancelAtPeriodEnd" => value is bool,
        "CacheStatus" => value is "Hit" or "Miss" or "Shared" or "Stale",
        "Reason" => value is "Cooldown" or "CircuitOpen" or "InvalidPayload" or "InvalidFields"
            or "IncompleteCoin" or "RequestFailed" or "Timeout" or "DailyQuotaExceeded"
            or "MonthlyQuotaExceeded" or "RateLimited",
        "Outcome" => value is "Success" or "TransportFailure" or "RateLimited" or "HttpFailure"
            or "Cancelled" or "Timeout" or "InvalidResponse" or "UnexpectedFailure" or "Rejected"
            or "Ignored" or "Duplicate" or "Processed" or "ValidationFailed" or "ProviderFailed"
            or "Started" or "PassFailed" or "AuthenticationFailed" or "PersistenceFailed" or "Created" or "Updated" or "Unchanged",
        "EventType" => value is null or "checkout.session.completed" or "invoice.paid" or "invoice.payment_failed"
            or "customer.subscription.created" or "customer.subscription.updated" or "customer.subscription.deleted",
        "PreviousStatus" or "CurrentStatus" => value is "None" or "Unknown" or "active" or "trialing"
            or "past_due" or "unpaid" or "canceled" or "paused" or "incomplete" or "incomplete_expired",
        _ => false
    };
}
