using backend.Features.Markets;
using backend.Infrastructure.Caching;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.TestDoubles;

internal static class MarketTestData
{
    public static async Task ExpireQuoteAsync(IServiceProvider services, int id)
    {
        using var scope = services.CreateScope();
        var market = scope.ServiceProvider.GetRequiredService<MarketService>();
        var quote = await market.GetCoinByIdAsync(default, id);
        Assert.NotNull(quote);
        var cache = services.GetRequiredService<ProviderCache>();
        cache.Set(Provider.CoinMarketCap, $"coin:{id}", quote.Value, DateTimeOffset.UtcNow.AddSeconds(-1));
    }
}
