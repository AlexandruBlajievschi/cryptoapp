using backend.Features.Markets.Contracts;
using backend.Features.Markets.Exceptions;
using backend.Features.Markets.Mapping;
using backend.Infrastructure.Caching;
using backend.Infrastructure.ExternalApis.CoinMarketCap;

namespace backend.Features.Markets;

public class MarketService(CoinMarketCapClient client, ProviderCache cache)
{
    private static string CoinKey(int id) => $"coin:{id}";

    public async Task<CacheResult<List<CoinDto>>> GetCoinsAsync(CancellationToken cancellationToken, int page, int limit)
    {
        var coins = await cache.GetAsync<List<CoinDto>>(Provider.CoinMarketCap, $"coins:{page}:{limit}", async () =>
        {
            var listings = await client.GetListingsAsync(cancellationToken, page, limit);
            var validCoins = listings.Data.Select(CoinMapper.ToDto).OfType<CoinDto>().ToList();
            return validCoins.Count == 0 ? null : validCoins;
        }, cancellationToken);

        if (coins is null) return new CacheResult<List<CoinDto>>([]);

        if (!coins.IsHit && coins.ExpiresAt is DateTimeOffset expiresAt)
        {
            foreach (var coin in coins.Value)
            {
                cache.Set(Provider.CoinMarketCap, CoinKey(coin.Id), coin, expiresAt, c => c.LastUpdatedUtc);
            }
        }

        return coins;
    }

    public Task<CacheResult<CoinDto>?> GetCoinByIdAsync(CancellationToken cancellationToken, int id)
    {
        return cache.GetAsync<CoinDto>(Provider.CoinMarketCap, CoinKey(id), async () =>
        {
            var coin = await client.GetCoinByIdAsync(cancellationToken, id);
            if (coin is null) return null;

            return CoinMapper.ToDto(coin) ??
                throw new MarketDataProviderException("Market data provider returned an incomplete coin.");
        }, cancellationToken, coin => coin.LastUpdatedUtc);
    }
}
