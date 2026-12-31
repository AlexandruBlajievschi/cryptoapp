using System.Net;
using backend.Infrastructure.Caching;
using System.Text.Json;
using backend.Features.Markets.Exceptions;
using backend.Infrastructure.ExternalApis.AlternativeMe.Models;

namespace backend.Infrastructure.ExternalApis.AlternativeMe;

public class AlternativeMeClient(HttpClient client, ILogger<AlternativeMeClient> logger)
{
    public async Task<FearAndGreedEntry> GetLatestAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await ProviderLog.GetAsync(client, "fng/", logger, Provider.AlternativeMe,
                "Sentiment", 1, cancellationToken, cancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new MarketDataProviderRateLimitException(response.Headers.RetryAfter?.ToString());
            }

            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<FearAndGreedResponse>(cancellationToken);
            if (result?.Metadata?.Error is not null)
            {
                throw new MarketDataProviderException("Alternative.me reported an API error.");
            }

            if (result?.Data is null || result.Data.Count == 0 || result.Data.Any(entry => entry is null))
            {
                throw new MarketDataProviderException("Alternative.me returned an invalid data collection.");
            }

            return result.Data[0];
        }
        catch (HttpRequestException exception)
        {
            throw new MarketDataProviderException("Alternative.me request failed.", exception);
        }
        catch (MarketDataProviderException exception) when (exception is not MarketDataProviderRateLimitException)
        {
            ProviderLog.Failure(logger, Provider.AlternativeMe, "Sentiment", "InvalidPayload");
            throw;
        }
        catch (JsonException exception)
        {
            ProviderLog.Failure(logger, Provider.AlternativeMe, "Sentiment", "InvalidPayload");
            throw new MarketDataProviderException("Alternative.me returned an invalid response.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MarketDataProviderTimeoutException("Alternative.me request timed out.", exception);
        }
    }
}
