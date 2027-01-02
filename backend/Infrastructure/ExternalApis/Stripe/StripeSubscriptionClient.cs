using Stripe;

namespace backend.Infrastructure.ExternalApis.Stripe;

public record SubscriptionState(string UserId, string CustomerId, string PriceId, string ProductId,
    string Status, DateTimeOffset PeriodEnd, bool CancelAtPeriodEnd);

public sealed class SubscriptionUnavailableException(System.Net.HttpStatusCode? status = null,
    TimeSpan? retryAfter = null) : Exception
{
    public System.Net.HttpStatusCode? Status { get; } = status;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

public sealed class StripeSubscriptionClient(SubscriptionService subscriptions,
    ILogger<StripeSubscriptionClient> logger)
{
    public async Task<SubscriptionState> GetAsync(string id, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        using var operation = new StripeOperationLog(logger, "SubscriptionGet", ct);
        try
        {
            var subscription = await subscriptions.GetAsync(id, cancellationToken: timeout.Token);
            if (subscription is null || subscription.Id != id || subscription.Livemode ||
                string.IsNullOrWhiteSpace(subscription.CustomerId) || string.IsNullOrWhiteSpace(subscription.Status) ||
                subscription.Items?.Data is not [var item] || subscription.Items.HasMore ||
                item?.Price is null || string.IsNullOrWhiteSpace(item.Price.Id) ||
                string.IsNullOrWhiteSpace(item.Price.ProductId) || item.CurrentPeriodEnd == default)
            {
                operation.Response(subscription?.StripeResponse?.StatusCode, valid: false);
                throw new SubscriptionUnavailableException();
            }

            operation.Response(subscription.StripeResponse?.StatusCode, valid: true);
            return new(subscription.Metadata?.GetValueOrDefault("userId") ?? "", subscription.CustomerId,
                item.Price.Id, item.Price.ProductId, subscription.Status, item.CurrentPeriodEnd.ToUniversalTime(),
                subscription.CancelAtPeriodEnd || subscription.CancelAt == item.CurrentPeriodEnd);
        }
        catch (Exception ex) when (ex is StripeException or HttpRequestException or OperationCanceledException
            or TimeoutException or System.Text.Json.JsonException or Newtonsoft.Json.JsonException)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            if (ex is StripeException stripe)
            {
                var retry = stripe.StripeResponse?.Headers?.RetryAfter;
                throw new SubscriptionUnavailableException(stripe.HttpStatusCode,
                    retry?.Delta ?? retry?.Date - DateTimeOffset.UtcNow);
            }
            if (ex is HttpRequestException http) throw new SubscriptionUnavailableException(http.StatusCode);
            throw new SubscriptionUnavailableException();
        }
    }
}
