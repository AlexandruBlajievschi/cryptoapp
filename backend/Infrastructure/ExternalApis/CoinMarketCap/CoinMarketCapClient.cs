using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using backend.Infrastructure.Caching;
using Microsoft.Extensions.Options;
using backend.Features.Markets.Exceptions;
using backend.Infrastructure.ExternalApis.CoinMarketCap.Models;

namespace backend.Infrastructure.ExternalApis.CoinMarketCap;

public class CoinMarketCapClient(HttpClient client, ProviderCache cache, TimeProvider clock,
    IOptions<CoinMarketCapOptions> options, CoinMarketCapCircuitBreaker circuit,
    ILogger<CoinMarketCapClient> logger)
{
    private readonly CoinMarketCapOptions _settings = options.Value;

    public async Task<CoinMarketCapListingsResponse> GetListingsAsync(CancellationToken cancellationToken, int page, int limit)
    {
        int start = (page - 1) * limit + 1;
        var url = $"listings/latest?start={start}&limit={limit}&convert=USD";

        return await GetResponseAsync("Listings", url, cancellationToken);
    }

    public async Task<CoinMarketCapCoin?> GetCoinByIdAsync(CancellationToken cancellationToken, int id)
    {
        var url = $"quotes/latest?id={id}&convert=USD&skip_invalid=true";
        var response = await GetResponseAsync("Quote", url, cancellationToken);

        return response.Data.FirstOrDefault(coin => coin.Id == id);
    }

    private async Task<CoinMarketCapListingsResponse> GetResponseAsync(string operation, string url, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long? requestVersion = null;
        var outcome = CoinMarketCapCircuitBreaker.Outcome.Inconclusive;
        try
        {
            requestVersion = circuit.Enter();
            var json = await GetWithRetriesAsync(operation, url, requestVersion.Value, cancellationToken);

            var listings = JsonSerializer.Deserialize<CoinMarketCapListingsResponse>(
                json,
                JsonSerializerOptions.Web);

            if (listings?.Data is null || listings.Data.Any(coin => coin is null ||
                coin.Quote?.Any(quote => quote is null) == true))
            {
                throw new JsonException("CoinMarketCap returned an invalid data collection.");
            }

            outcome = CoinMarketCapCircuitBreaker.Outcome.Success;
            return listings;
        }
        catch (MarketCircuitOpenException exception)
        {
            ProviderLog.Blocked(logger, Provider.CoinMarketCap, operation, "CircuitOpen", exception.RetryAfterSeconds);
            throw;
        }
        catch (HttpRequestException exception)
        {
            if (exception.StatusCode is HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError
                || IsTransientConnection(exception))
                outcome = CoinMarketCapCircuitBreaker.Outcome.Failure;

            ProviderLog.Failure(logger, Provider.CoinMarketCap, operation, "RequestFailed");
            throw new MarketDataProviderException("Market data provider is unavailable.", exception)
            {
                IsTransient = outcome == CoinMarketCapCircuitBreaker.Outcome.Failure
            };
        }
        catch (JsonException exception)
        {
            ProviderLog.Failure(logger, Provider.CoinMarketCap, operation, "InvalidPayload");
            throw new MarketDataProviderException("Market data provider returned an invalid response.", exception);
        }
        catch (OperationCanceledException exception)
        when (!cancellationToken.IsCancellationRequested)
        {
            outcome = CoinMarketCapCircuitBreaker.Outcome.Failure;
            ProviderLog.Failure(logger, Provider.CoinMarketCap, operation, "Timeout");
            throw new MarketDataProviderTimeoutException("Market data provider timed out.", exception);
        }
        finally
        {
            if (requestVersion.HasValue) circuit.Complete(requestVersion.Value, outcome);
        }
    }

    private async Task<string> GetWithRetriesAsync(string operation, string url, long requestVersion, CancellationToken caller)
    {
        var started = clock.GetTimestamp();
        using var deadline = new CancellationTokenSource(_settings.TotalTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller, deadline.Token);
        var token = linked.Token;

        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (attempt > 0) circuit.CheckRetry(requestVersion);
            cache.CheckCooldown(Provider.CoinMarketCap, operation);
            var canRetry = attempt < _settings.MaxRetries;
            var delay = Backoff(attempt);

            try
            {
                using var response = await ProviderLog.GetAsync(client, url, logger, Provider.CoinMarketCap,
                    operation, attempt + 1, token, caller);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var remaining = _settings.TotalTimeout - clock.GetElapsedTime(started);
                    delay = await RateLimitDelayAsync(operation, response, canRetry, delay, remaining, token);
                }
                else if (!canRetry || !IsTransient(response.StatusCode))
                {
                    response.EnsureSuccessStatusCode();
                    return await response.Content.ReadAsStringAsync(token);
                }
            }
            catch (OperationCanceledException) when (canRetry && !token.IsCancellationRequested)
            {
                // Only the HttpClient attempt timed out. The overall deadline still applies.
            }
            catch (HttpRequestException ex) when (canRetry && IsTransientConnection(ex))
            {
                // A transport failure can occur before any HTTP response arrives.
            }

            await Task.Delay(delay, clock, token);
        }
    }

    private static bool IsTransientConnection(HttpRequestException ex) =>
        ex.StatusCode is null && ex.HttpRequestError is HttpRequestError.ConnectionError
            or HttpRequestError.ResponseEnded or HttpRequestError.NameResolutionError or HttpRequestError.Unknown;

    private TimeSpan Backoff(int attempt)
    {
        var jitter = 0.8 + Random.Shared.NextDouble() * 0.4;
        return _settings.InitialBackoff * Math.Pow(2, attempt) * jitter;
    }

    private static bool IsTransient(HttpStatusCode status) => status is
        HttpStatusCode.RequestTimeout or HttpStatusCode.InternalServerError or
        HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private async Task<TimeSpan> RateLimitDelayAsync(string operation, HttpResponseMessage response, bool canRetry,
        TimeSpan backoff, TimeSpan remaining, CancellationToken token)
    {
        var retryAfter = response.Headers.RetryAfter?.ToString();
        var cooldown = cache.StartCooldown(Provider.CoinMarketCap, retryAfter);
        var delay = cooldown > backoff ? cooldown : backoff;
        var quota = await QuotaFailureAsync(response.Content, token);
        if (quota is not null || !canRetry || retryAfter is null || delay >= remaining)
        {
            ProviderLog.Failure(logger, Provider.CoinMarketCap, operation, quota ?? "RateLimited");
            throw new MarketDataProviderRateLimitException(retryAfter);
        }

        return delay;
    }

    private sealed record ProviderError(ErrorStatus? Status);
    private sealed record ErrorStatus([property: JsonPropertyName("error_code")] int Code);

    private static async Task<string?> QuotaFailureAsync(HttpContent content, CancellationToken token)
    {
        try
        {
            var body = await content.ReadAsStringAsync(token);
            var error = JsonSerializer.Deserialize<ProviderError>(body, JsonSerializerOptions.Web);
            return error?.Status?.Code switch
            {
                1009 => "DailyQuotaExceeded",
                1010 => "MonthlyQuotaExceeded",
                _ => null
            };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            // Empty, malformed or unsupported charset. The 429 and cooldown still apply.
            return null;
        }
    }
}
