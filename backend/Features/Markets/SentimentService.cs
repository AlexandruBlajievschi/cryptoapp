using backend.Features.Markets.Contracts;
using backend.Features.Markets.Exceptions;
using backend.Features.Markets.Mapping;
using backend.Infrastructure;
using backend.Infrastructure.Caching;
using backend.Infrastructure.ExternalApis.AlternativeMe;

namespace backend.Features.Markets;

public class SentimentService(AlternativeMeClient client, ProviderCache cache, ILogger<SentimentService> logger)
{
    public async Task<CacheResult<SentimentDto>> GetCurrentAsync(CancellationToken cancellationToken)
    {
        try
        {
            var sentiment = await cache.GetAsync<SentimentDto>(Provider.AlternativeMe, "sentiment", async () =>
            {
                var entry = await client.GetLatestAsync(cancellationToken);
                return SentimentMapper.ToDto(entry);
            }, cancellationToken);

            if (sentiment is null)
                ProviderLog.Failure(logger, Provider.AlternativeMe, "Sentiment", "InvalidFields");

            return sentiment ?? new CacheResult<SentimentDto>(SentimentDto.Unavailable);
        }
        catch (MarketDataProviderException)
        {
            logger.LogWarning("Market sentiment is unavailable.");
            return new CacheResult<SentimentDto>(SentimentDto.Unavailable);
        }
    }
}
