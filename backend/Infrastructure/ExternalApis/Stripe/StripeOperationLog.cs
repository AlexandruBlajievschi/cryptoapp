using System.Diagnostics;
using System.Net;
using Stripe;

namespace backend.Infrastructure.ExternalApis.Stripe;

// One SDK operation includes any retries performed inside Stripe.net.
internal sealed class StripeOperationLog(ILogger logger, string operation, CancellationToken caller) : IDisposable
{
    private readonly long _started = Stopwatch.GetTimestamp();
    private string _outcome = "UnexpectedFailure";
    private HttpStatusCode? _status;

    public void Response(HttpStatusCode? status, bool valid)
    {
        _status = status;
        _outcome = valid ? "Success" : "InvalidResponse";
    }

    public void Failed(Exception error)
    {
        _status = error switch
        {
            StripeException stripe when stripe.HttpStatusCode != 0 => stripe.HttpStatusCode,
            HttpRequestException http => http.StatusCode,
            _ => null
        };
        _outcome = error switch
        {
            _ when caller.IsCancellationRequested => "Cancelled",
            _ when _status == HttpStatusCode.TooManyRequests => "RateLimited",
            _ when _status == HttpStatusCode.RequestTimeout => "Timeout",
            OperationCanceledException or TimeoutException => "Timeout",
            System.Text.Json.JsonException or Newtonsoft.Json.JsonException => "InvalidResponse",
            _ when _status is not null => "HttpFailure",
            _ when error.InnerException is OperationCanceledException or TimeoutException => "Timeout",
            _ => "TransportFailure"
        };
    }

    public void Dispose()
    {
        var level = _outcome is "Success" or "Cancelled" ? LogLevel.Information : LogLevel.Warning;
        logger.Log(level, new EventId(4005, "ProviderOperation"),
            "ProviderOperation Provider={Provider} Operation={Operation} StatusCode={StatusCode} " +
            "DurationMs={DurationMs} Outcome={Outcome} TraceId={TraceId}",
            "Stripe", operation, (int?)_status, Stopwatch.GetElapsedTime(_started).TotalMilliseconds,
            _outcome, Activity.Current?.TraceId);
    }
}
