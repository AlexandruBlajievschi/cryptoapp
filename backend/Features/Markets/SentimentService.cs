using System.Net.Http.Headers;
using backend.Features.Markets.Contracts;
using backend.Features.Markets.Exceptions;
using backend.Features.Markets.Mapping;
using backend.Infrastructure.ExternalApis.AlternativeMe;
using Microsoft.Extensions.Caching.Memory;

namespace backend.Features.Markets;

public class SentimentService(AlternativeMeClient client, IMemoryCache cache, ILogger<SentimentService> logger)
{
    private const string RateLimitKey = "AlternativeMe:RateLimited";
    private const string CacheKey = "Market:Sentiment";

    public async Task<SentimentDto> GetCurrentAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (cache.TryGetValue(CacheKey, out SentimentDto? cached) && cached is not null)
        {
            return cached;
        }

        if (cache.TryGetValue(RateLimitKey, out _))
        {
            return SentimentDto.Unavailable;
        }

        try
        {
            var entry = await client.GetLatestAsync(cancellationToken);
            var sentiment = SentimentMapper.ToDto(entry);
            if (sentiment is null)
            {
                logger.LogWarning("Alternative.me returned missing or invalid sentiment fields.");
                return SentimentDto.Unavailable;
            }

            return cache.Set(CacheKey, sentiment, TimeSpan.FromHours(1));
        }
        catch (MarketDataProviderRateLimitException exception)
        {
            RetryConditionHeaderValue.TryParse(exception.RetryAfter, out var retry);
            var retryAt = retry?.Date ?? DateTimeOffset.UtcNow.Add(retry?.Delta ?? TimeSpan.FromMinutes(1));
            cache.Set(RateLimitKey, true, retryAt);
            logger.LogWarning("Alternative.me returned HTTP 429. Next attempt allowed at {RetryAt}.", retryAt);
        }
        catch (MarketDataProviderException exception)
        {
            logger.LogWarning(exception, "Market sentiment is unavailable.");
        }

        return SentimentDto.Unavailable;
    }
}
