using backend.Test.TestDoubles;
using backend.Features.Markets.Exceptions;
using backend.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;

namespace backend.Test.Unit.Infrastructure.Caching;

public class ProviderCacheTests : IDisposable
{
    private readonly RecordingLogger<ProviderCache> _log = new();
    private readonly MemoryCache _memory = new(new MemoryCacheOptions());
    private readonly ProviderCache _cache;

    public ProviderCacheTests()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ProviderCache:CoinMarketCap"] = "00:05:00",
            ["ProviderCache:AlternativeMe"] = "01:00:00",
            ["ProviderCache:RateLimitCooldown"] = "00:01:00"
        }).Build();

        _cache = new ProviderCache(_memory, settings, TimeProvider.System, _log);
    }

    public void Dispose() => _memory.Dispose();

    [Fact]
    public async Task NewerRetainedQuoteCannotBePromotedByOlderListing()
    {
        var clock = new backend.Test.TestDoubles.TestClock();
        using var memory = new MemoryCache(new MemoryCacheOptions { Clock = clock });
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ProviderCache:CoinMarketCapStaleWindow"] = "00:00:20"
        }).Build();
        var cache = new ProviderCache(memory, settings, clock, _log);
        var original = clock.UtcNow;
        cache.Set(Provider.CoinMarketCap, "coin:1", "newer", original.AddSeconds(5));
        clock.Advance(5);
        var result = cache.Set(Provider.CoinMarketCap, "coin:1", "older", original.AddMinutes(5),
            value => value == "newer" ? original : original.AddMinutes(-1));
        Assert.Equal("older", result.Value);
        Assert.Equal("newer", cache.GetRetainedMarketData<string>("coin:1")?.Value);
        await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(() => cache.GetAsync<string>(
            Provider.CoinMarketCap, "coin:1", () => throw new MarketDataProviderTimeoutException(
                "timeout", new TimeoutException()), default));
        clock.Advance(20);
        Assert.Null(cache.GetRetainedMarketData<string>("coin:1"));
    }

    [Fact]
    public async Task ProvidersKeepSeparateValuesForTheSameKey()
    {
        Task<CacheResult<string>?> Read(Provider provider) =>
            _cache.GetAsync(provider, "latest", () => Task.FromResult<string?>(provider.ToString()), CancellationToken.None);

        Assert.Equal("CoinMarketCap", (await Read(Provider.CoinMarketCap))?.Value);
        Assert.Equal("AlternativeMe", (await Read(Provider.AlternativeMe))?.Value);
    }

    [Fact]
    public async Task SentimentCooldownDoesNotBlockMarketQuotes()
    {
        Task<string?> Limited() => throw new MarketDataProviderRateLimitException("60");
        await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(() =>
            _cache.GetAsync(Provider.AlternativeMe, "latest", Limited, CancellationToken.None));

        var quote = await _cache.GetAsync(Provider.CoinMarketCap, "latest",
            () => Task.FromResult<string?>("quote"), CancellationToken.None);
        Assert.Equal("quote", quote?.Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IdenticalRequestsShareTheSameCallIncludingFailures(bool success)
    {
        var pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<string?> Fetch()
        {
            calls++;
            return pending.Task;
        }

        var first = _cache.GetAsync(Provider.CoinMarketCap, "coin:1", Fetch, CancellationToken.None);
        var second = _cache.GetAsync(Provider.CoinMarketCap, "coin:1", Fetch, CancellationToken.None);
        Assert.Equal(1, calls);
        Assert.Collection(_log.Events,
            entry => Assert.Equal("Miss", entry.Fields["CacheStatus"]),
            entry => Assert.Equal("Shared", entry.Fields["CacheStatus"]));
        if (success)
        {
            pending.SetResult("quote");
            Assert.Equal("quote", (await first)?.Value);
            Assert.Equal("quote", (await second)?.Value);
        }
        else
        {
            pending.SetException(new MarketDataProviderException("Unavailable"));
            await Assert.ThrowsAsync<MarketDataProviderException>(() => first);
            await Assert.ThrowsAsync<MarketDataProviderException>(() => second);
        }
    }

    [Fact]
    public async Task CancelledFirstRequestAllowsAnotherCallerToFinish()
    {
        using var cancellation = new CancellationTokenSource();
        var pending = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = _cache.GetAsync(Provider.CoinMarketCap, "coin:1", () => pending.Task, cancellation.Token);
        var second = _cache.GetAsync(Provider.CoinMarketCap, "coin:1", () => Task.FromResult<string?>("quote"), CancellationToken.None);
        cancellation.Cancel();
        pending.SetCanceled(cancellation.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.Equal("quote", (await second)?.Value);
    }
}
