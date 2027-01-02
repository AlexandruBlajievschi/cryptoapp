using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace backend.Infrastructure.ExternalApis.Stripe;

public record CheckoutSession(string Id, string Status, string? Url, string? SubscriptionId);

public interface IStripeCheckoutClient
{
    Task<CheckoutSession> CreateAsync(string userId, string key, CancellationToken ct);
    Task<CheckoutSession> GetAsync(string id, string userId, CancellationToken ct);
    Task<string?> FindSessionIdAsync(string userId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct);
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

    public Task<string?> FindSessionIdAsync(string userId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        // Include clock skew around the possible POSTs. Never infer absence from a partial page.
        var query = new SessionListOptions
        {
            Created = new DateRangeOptions
            {
                GreaterThanOrEqual = start.AddMinutes(-5).UtcDateTime,
                LessThanOrEqual = end.AddMinutes(5).UtcDateTime
            },
            Limit = 100
        };
        return ExecuteAsync("CheckoutList", token => sessions.ListAsync(query, cancellationToken: token), page =>
        {
            if (page is not { Object: "list", HasMore: false, Data: not null } || !IsCompletePage(page) ||
                page.Data.Any(s => s is null || s.Livemode || string.IsNullOrWhiteSpace(s.Id) ||
                    s.Mode is not ("payment" or "setup" or "subscription") ||
                    (s.Mode == "subscription" && string.IsNullOrWhiteSpace(s.ClientReferenceId))))
                throw new CheckoutProviderException(false);

            var matches = page.Data.Where(s => s.Mode == "subscription" && s.ClientReferenceId == userId).ToList();
            return matches.Count switch
            {
                0 => null,
                1 => matches[0].Id,
                _ => throw new CheckoutProviderException(false)
            };
        }, ct);
    }

    private static bool IsCompletePage(StripeList<Session> page)
    {
        // The SDK defaults an omitted has_more to false. Require explicit proof of a complete list.
        if (string.IsNullOrEmpty(page.StripeResponse?.Content)) return false;
        using var document = System.Text.Json.JsonDocument.Parse(page.StripeResponse.Content);
        var root = document.RootElement;
        return root.ValueKind == System.Text.Json.JsonValueKind.Object &&
            root.TryGetProperty("has_more", out var more) && more.ValueKind == System.Text.Json.JsonValueKind.False &&
            root.TryGetProperty("data", out var data) && data.ValueKind == System.Text.Json.JsonValueKind.Array &&
            data.GetArrayLength() == page.Data.Count;
    }

    private Task<CheckoutSession> SendAsync(Func<CancellationToken, Task<Session>> send,
        string userId, string? expectedId, CancellationToken ct) =>
        ExecuteAsync(expectedId is null ? "CheckoutCreate" : "CheckoutGet", send, session =>
        {
            if (session is null || session.Livemode || session.ClientReferenceId != userId ||
                string.IsNullOrWhiteSpace(session.Id) || session.Mode != "subscription" ||
                (expectedId != null && session.Id != expectedId) ||
                session.Status is not ("open" or "complete" or "expired") ||
                (expectedId == null && session.Status != "open") ||
                (session.Status == "open" && !IsCheckoutUrl(session.Url)))
                throw new CheckoutProviderException(false);
            return new CheckoutSession(session.Id, session.Status, session.Url, session.SubscriptionId);
        }, ct);

    private async Task<TResult> ExecuteAsync<TResponse, TResult>(string name,
        Func<CancellationToken, Task<TResponse>> send, Func<TResponse, TResult> validate, CancellationToken ct)
        where TResponse : IStripeEntity
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        using var operation = new StripeOperationLog(logger, name, ct);
        try
        {
            var response = await send(timeout.Token);
            try
            {
                var result = validate(response);
                operation.Response(response.StripeResponse?.StatusCode, valid: true);
                return result;
            }
            catch (CheckoutProviderException)
            {
                operation.Response(response?.StripeResponse?.StatusCode, valid: false);
                throw;
            }
        }
        catch (StripeException ex)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            var status = (int)ex.HttpStatusCode;
            throw new CheckoutProviderException(status is 0 or 408 or 429 or >= 500);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or Newtonsoft.Json.JsonException)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            throw new CheckoutProviderException(false);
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
