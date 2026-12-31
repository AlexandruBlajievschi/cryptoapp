using System.Diagnostics;
using System.Net;
using backend.Infrastructure.Caching;

namespace backend.Infrastructure;

internal static class ProviderLog
{
    // One event per buffered HTTP request, independent of retries and payload validation.
    public static async Task<HttpResponseMessage> GetAsync(HttpClient client, string url, ILogger logger,
        Provider provider, string operation, int attempt, CancellationToken token, CancellationToken caller)
    {
        token.ThrowIfCancellationRequested();
        var started = Stopwatch.GetTimestamp();
        int? status = null;
        var outcome = "TransportFailure";
        try
        {
            var response = await client.GetAsync(url, token);
            status = (int)response.StatusCode;
            outcome = response.StatusCode switch
            {
                HttpStatusCode.TooManyRequests => "RateLimited",
                _ when response.IsSuccessStatusCode => "Success",
                _ => "HttpFailure"
            };
            return response;
        }
        catch (OperationCanceledException)
        {
            outcome = caller.IsCancellationRequested ? "Cancelled" : "Timeout";
            throw;
        }
        finally
        {
            var level = outcome is "Success" or "Cancelled" ? LogLevel.Information : LogLevel.Warning;
            logger.Log(level, new EventId(4001, "ProviderAttempt"),
                "ProviderAttempt Provider={Provider} Operation={Operation} Attempt={Attempt} " +
                "StatusCode={StatusCode} DurationMs={DurationMs} Outcome={Outcome} TraceId={TraceId}",
                provider, operation, attempt, status, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                outcome, Activity.Current?.TraceId);
        }
    }

    public static void Failure(ILogger logger, Provider provider, string operation, string reason) =>
        logger.LogWarning(new EventId(4002, "ProviderFailure"),
            "ProviderFailure Provider={Provider} Operation={Operation} Reason={Reason} TraceId={TraceId}",
            provider, operation, reason, Activity.Current?.TraceId);

    public static void Blocked(ILogger logger, Provider provider, string operation, string reason, long seconds) =>
        logger.LogWarning(new EventId(4003, "ProviderBlocked"),
            "ProviderBlocked Provider={Provider} Operation={Operation} Reason={Reason} RemainingSeconds={RemainingSeconds} TraceId={TraceId}",
            provider, operation, reason, seconds, Activity.Current?.TraceId);
}
