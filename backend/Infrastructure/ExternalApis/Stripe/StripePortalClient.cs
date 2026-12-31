using Microsoft.Extensions.Options;
using Stripe;
using Stripe.BillingPortal;

namespace backend.Infrastructure.ExternalApis.Stripe;

public sealed class PortalProviderException(bool temporary) : Exception
{
    public bool Temporary => temporary;
}

public sealed class StripePortalClient(SessionService sessions, IOptions<StripeOptions> options,
    ILogger<StripePortalClient> logger)
{
    public async Task<string> CreateAsync(string customer, CancellationToken ct)
    {
        var request = new SessionCreateOptions
        {
            Customer = customer,
            ReturnUrl = options.Value.FrontendOrigin + "/premium?portal=return"
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(6));
        using var operation = new StripeOperationLog(logger, "PortalCreate", ct);
        try
        {
            var session = await sessions.CreateAsync(request, cancellationToken: timeout.Token);
            if (session is null || session.Livemode || session.Customer != customer ||
                string.IsNullOrWhiteSpace(session.Id) ||
                !Uri.TryCreate(session.Url, UriKind.Absolute, out var url) ||
                url.Scheme != "https" || url.Host != "billing.stripe.com" ||
                !url.IsDefaultPort || url.UserInfo.Length != 0 ||
                !url.AbsolutePath.StartsWith("/p/session", StringComparison.Ordinal))
            {
                operation.Response(session?.StripeResponse?.StatusCode, valid: false);
                throw new PortalProviderException(false);
            }
            operation.Response(session.StripeResponse?.StatusCode, valid: true);
            return session.Url;
        }
        catch (StripeException ex)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            var status = (int)ex.HttpStatusCode;
            throw new PortalProviderException(status is 0 or 408 or 429 or >= 500);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or TimeoutException
            or System.Text.Json.JsonException or Newtonsoft.Json.JsonException)
        {
            operation.Failed(ex);
            ct.ThrowIfCancellationRequested();
            throw new PortalProviderException(ex is HttpRequestException or OperationCanceledException or TimeoutException);
        }
    }
}
