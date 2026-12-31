using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace backend.Infrastructure.ExternalApis.Stripe;

public record CheckoutSession(string Id, string Status, string? Url, string? SubscriptionId);

public interface IStripeCheckoutClient
{
    Task<CheckoutSession> CreateAsync(string userId, string key, CancellationToken ct);
    Task<CheckoutSession> GetAsync(string id, string userId, CancellationToken ct);
}

public class CheckoutProviderException(bool temporary) : Exception
{
    public bool Temporary => temporary;
}

public class StripeCheckoutClient(SessionService sessions, IOptions<StripeOptions> options,
    ILogger<StripeCheckoutClient> logger) : IStripeCheckoutClient
{
    public Task<CheckoutSession> CreateAsync(string userId, string key, CancellationToken ct)
    {
        var settings = options.Value;
        var request = new SessionCreateOptions
        {
            Mode = "subscription",
            ClientReferenceId = userId,
            SubscriptionData = new() { Metadata = new() { ["userId"] = userId } },
            LineItems = [new() { Price = settings.PriceId, Quantity = 1 }],
            SuccessUrl = settings.FrontendOrigin + "/premium?checkout=success",
            CancelUrl = settings.FrontendOrigin + "/premium?checkout=cancel"
        };
        return SendAsync(token => sessions.CreateAsync(request, new RequestOptions { IdempotencyKey = key }, token),
            userId, null, ct);
    }

    public Task<CheckoutSession> GetAsync(string id, string userId, CancellationToken ct) =>
        SendAsync(token => sessions.GetAsync(id, cancellationToken: token), userId, id, ct);

    private async Task<CheckoutSession> SendAsync(Func<CancellationToken, Task<Session>> send,
        string userId, string? expectedId, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        using var operation = new StripeOperationLog(logger, expectedId is null ? "CheckoutCreate" : "CheckoutGet", ct);
        try
        {
            var session = await send(timeout.Token);
            if (session is null || session.Livemode || session.ClientReferenceId != userId ||
                string.IsNullOrWhiteSpace(session.Id) || session.Mode != "subscription" ||
                (expectedId != null && session.Id != expectedId) ||
                session.Status is not ("open" or "complete" or "expired") ||
                (expectedId == null && session.Status != "open") ||
                (session.Status == "open" && !IsCheckoutUrl(session.Url)))
            {
                operation.Response(session?.StripeResponse?.StatusCode, valid: false);
                throw new CheckoutProviderException(false);
            }
            operation.Response(session.StripeResponse?.StatusCode, valid: true);
            return new(session.Id, session.Status, session.Url, session.SubscriptionId);
        }
        catch (StripeException ex)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            var status = (int)ex.HttpStatusCode;
            throw new CheckoutProviderException(status is 0 or 408 or 429 or >= 500);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutException)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            throw new CheckoutProviderException(true);
        }
    }

    private static bool IsCheckoutUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.Host == "checkout.stripe.com" && uri.IsDefaultPort && uri.UserInfo.Length == 0;
}
