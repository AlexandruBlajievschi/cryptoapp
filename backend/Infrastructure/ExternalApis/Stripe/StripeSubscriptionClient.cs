using Stripe;

namespace backend.Infrastructure.ExternalApis.Stripe;

public record SubscriptionState(string UserId, string CustomerId, string PriceId, string ProductId,
    string Status, DateTimeOffset PeriodEnd, bool CancelAtPeriodEnd);

public sealed class SubscriptionUnavailableException : Exception;

public sealed class StripeSubscriptionClient(SubscriptionService subscriptions,
    ILogger<StripeSubscriptionClient> logger)
{
    public async Task<SubscriptionState> GetAsync(string id, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            var subscription = await subscriptions.GetAsync(id, cancellationToken: timeout.Token);
            if (subscription is null || subscription.Id != id || subscription.Livemode ||
                string.IsNullOrWhiteSpace(subscription.CustomerId) || string.IsNullOrWhiteSpace(subscription.Status) ||
                subscription.Items?.Data is not [var item] || subscription.Items.HasMore ||
                item?.Price is null || string.IsNullOrWhiteSpace(item.Price.Id) ||
                string.IsNullOrWhiteSpace(item.Price.ProductId) || item.CurrentPeriodEnd == default)
            {
                logger.LogWarning("Invalid Stripe subscription response");
                throw new SubscriptionUnavailableException();
            }

            return new(subscription.Metadata?.GetValueOrDefault("userId") ?? "", subscription.CustomerId,
                item.Price.Id, item.Price.ProductId, subscription.Status, item.CurrentPeriodEnd.ToUniversalTime(),
                subscription.CancelAtPeriodEnd || subscription.CancelAt == item.CurrentPeriodEnd);
        }
        catch (Exception ex) when (ex is StripeException or HttpRequestException or OperationCanceledException
            or TimeoutException or System.Text.Json.JsonException or Newtonsoft.Json.JsonException)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Stripe subscription lookup failed ({ErrorType})", ex.GetType().Name);
            throw new SubscriptionUnavailableException();
        }
    }
}
