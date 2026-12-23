using System.Text.Json;
using Microsoft.Extensions.Options;
using Stripe;

namespace backend.Infrastructure.ExternalApis.Stripe;

public record SubscriptionEvent(string Id, string Type, string SubscriptionId);

public sealed class InvalidWebhookException : Exception;

public sealed class StripeWebhookVerifier(IOptions<StripeOptions> options)
{
    // Null means a verified event unrelated to subscription billing.
    public SubscriptionEvent? Verify(string body, string signature)
    {
        if (string.IsNullOrWhiteSpace(signature)) throw new InvalidWebhookException();
        try
        {
            EventUtility.ValidateSignature(body, signature, options.Value.WebhookSecret, 300);
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var id = Field(root, "id");
            var type = Field(root, "type");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(type) ||
                !root.TryGetProperty("livemode", out var live) || live.ValueKind != JsonValueKind.False)
                throw new InvalidWebhookException();

            if (!root.TryGetProperty("data", out var data) || !data.TryGetProperty("object", out var obj)
                || obj.ValueKind != JsonValueKind.Object)
                throw new InvalidWebhookException();

            string? subscription;
            switch (type)
            {
                case "customer.subscription.created":
                case "customer.subscription.updated":
                case "customer.subscription.deleted":
                    subscription = Field(obj, "id");
                    break;
                case "checkout.session.completed":
                    if (Field(obj, "mode") != "subscription") return null;
                    subscription = Field(obj, "subscription");
                    break;
                case "invoice.paid":
                case "invoice.payment_failed":
                    // Current Stripe API nests the subscription under parent. Older snapshots used a direct ID.
                    subscription = Field(obj, "subscription");
                    if (obj.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object &&
                        parent.TryGetProperty("subscription_details", out var details) &&
                        details.ValueKind == JsonValueKind.Object)
                        subscription = Field(details, "subscription");
                    if (subscription is null) return null; // One-off invoice.
                    break;
                default:
                    return null;
            }

            if (subscription is null || !subscription.StartsWith("sub_", StringComparison.Ordinal)
                || subscription.Length <= 4 || subscription.Length > 255 || id.Length > 255)
                throw new InvalidWebhookException();
            return new(id, type, subscription);
        }
        catch (Exception ex) when (ex is StripeException or JsonException or FormatException
            or OverflowException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidWebhookException();
        }
    }

    private static string? Field(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) ? value.GetString() : null;
}
