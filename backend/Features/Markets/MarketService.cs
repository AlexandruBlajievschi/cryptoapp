using backend.Features.Markets.Contracts;
using backend.Features.Markets.Exceptions;
using backend.Features.Markets.Mapping;
using backend.Infrastructure;
using backend.Infrastructure.Caching;
using backend.Infrastructure.ExternalApis.CoinMarketCap;

namespace backend.Features.Markets;

public class MarketService(CoinMarketCapClient client, ProviderCache cache, ILogger<MarketService> logger)
{
    private static string CoinKey(int id) => $"coin:{id}";

    public async Task<CacheResult<List<CoinDto>>> GetCoinsAsync(
        CancellationToken cancellationToken, int page, int limit, bool allowStale)
    {
        var key = $"coins:{page}:{limit}";
        var coins = await GetForDisplayAsync<List<CoinDto>>(key, allowStale, cancellationToken, async () =>
        {
            var listings = await client.GetListingsAsync(cancellationToken, page, limit);
            var validCoins = listings.Data.Select(CoinMapper.ToDto).OfType<CoinDto>().ToList();
            return validCoins.Count == 0 ? null : validCoins;
        });

        if (coins is null) return new CacheResult<List<CoinDto>>([]);

        if (coins.Status == CacheStatus.Miss && coins.ExpiresAt is DateTimeOffset expiresAt)
        {
            foreach (var coin in coins.Value)
            {
                cache.Set(Provider.CoinMarketCap, CoinKey(coin.Id), coin, expiresAt, c => c.LastUpdatedUtc);
            }
        }

        return coins;
    }

    public Task<CacheResult<CoinDto>?> GetCoinForDisplayAsync(CancellationToken token, int id, bool allowStale) =>
        GetForDisplayAsync<CoinDto>(CoinKey(id), allowStale, token, () => FetchCoinAsync(token, id),
            coin => coin.LastUpdatedUtc);

    public Task<CacheResult<CoinDto>?> GetCoinByIdAsync(CancellationToken token, int id) =>
        cache.GetAsync<CoinDto>(Provider.CoinMarketCap, CoinKey(id), () => FetchCoinAsync(token, id),
            token, coin => coin.LastUpdatedUtc);

    private async Task<CoinDto?> FetchCoinAsync(CancellationToken token, int id)
    {
        var coin = await client.GetCoinByIdAsync(token, id);
        if (coin is null) return null;

        var mapped = CoinMapper.ToDto(coin);
        if (mapped is not null) return mapped;

        ProviderLog.Failure(logger, Provider.CoinMarketCap, "Quote", "IncompleteCoin");
        throw new MarketDataProviderException("Market data provider returned an incomplete coin.");
    }

    private async Task<CacheResult<T>?> GetForDisplayAsync<T>(string key, bool allowStale,
        CancellationToken token, Func<Task<T?>> fetch, Func<T, DateTimeOffset>? updatedAt = null) where T : class
    {
        // Only the refresh is shared with trades, valuations and watchlist validation.
        try
        {
            return await cache.GetAsync(Provider.CoinMarketCap, key, fetch, token, updatedAt);
        }
        catch (MarketDataProviderException error) when (allowStale && (error.IsTransient ||
            error is MarketCircuitOpenException or MarketDataProviderRateLimitException or MarketDataProviderTimeoutException))
        {
            token.ThrowIfCancellationRequested();
            var retained = cache.GetRetainedMarketData<T>(key);
            if (retained is null) throw;
            return retained;
        }
    }
}
