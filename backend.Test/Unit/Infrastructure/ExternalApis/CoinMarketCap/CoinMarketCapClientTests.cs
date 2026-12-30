using System.Net;
using System.Text.Json;
using backend.Features.Markets.Exceptions;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Test.TestDoubles.Http;
using backend.Infrastructure.Caching;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace backend.Test.Unit.Infrastructure.ExternalApis.CoinMarketCap;

public class CoinMarketCapClientTests : IDisposable
{
    private readonly MemoryCache _memory = new(new MemoryCacheOptions());
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly CoinMarketCapOptions _settings = new()
    {
        TotalTimeout = TimeSpan.FromSeconds(10),
        AttemptTimeout = TimeSpan.FromSeconds(3),
        InitialBackoff = TimeSpan.FromMilliseconds(250),
        MaxRetries = 0
    };
    private readonly ProviderCache _cache;

    public CoinMarketCapClientTests()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ProviderCache:RateLimitCooldown"] = "00:01:00",
            ["ProviderCache:CoinMarketCap"] = "00:05:00"
        }).Build();
        _cache = new ProviderCache(_memory, config, _clock);
    }

    public void Dispose() => _memory.Dispose();

    [Fact]
    public void RetrySettingsEnforceBudgetAndAttemptLimits()
    {
        Assert.True(_settings.HasValidRetrySettings());
        _settings.MaxRetries = 3;
        Assert.False(_settings.HasValidRetrySettings());
        _settings.MaxRetries = 2;
        _settings.AttemptTimeout = TimeSpan.FromSeconds(11);
        Assert.False(_settings.HasValidRetrySettings());
        _settings.AttemptTimeout = TimeSpan.FromSeconds(3);
        _settings.InitialBackoff = TimeSpan.Zero;
        Assert.False(_settings.HasValidRetrySettings());
    }

    private CoinMarketCapClient CreateMarketClient(HttpClient client) =>
        new(client, _cache, _clock, Options.Create(_settings));

    private static HttpResponseMessage Response(int status, string? retryAfter = null, string body = """{"data":[]}""")
    {
        var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body) };
        if (retryAfter != null) response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
        return response;
    }

    [Theory]
    [InlineData(408)]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(504)]
    public async Task TransientFailuresStopAfterTwoIncreasingBackoffs(int status)
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(_ => Response(status));
        using var http = CreateClient(handler);
        var pending = CreateMarketClient(http).GetListingsAsync(default, 1, 50);

        _clock.Advance(TimeSpan.FromMilliseconds(199));
        Assert.Equal(1, handler.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(102));
        Assert.Equal(2, handler.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(399));
        Assert.Equal(2, handler.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(202));
        await Assert.ThrowsAsync<MarketDataProviderException>(() => pending);
        Assert.Equal(3, handler.Calls);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(200)]
    public async Task PermanentErrorsAndMalformedJsonAreNeverRetried(int status)
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(_ => Response(status, body: "invalid"));
        using var http = CreateClient(handler);
        await Assert.ThrowsAsync<MarketDataProviderException>(() =>
            CreateMarketClient(http).GetListingsAsync(default, 1, 50).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("Tue, 01 Jan 2030 00:00:02 GMT")]
    public async Task ShortCooldownBlocksOtherMissesThenAllowsRecovery(string retryAfter)
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(call => call == 1 ? Response(429, retryAfter) : Response(200));
        using var http = CreateClient(handler);
        var client = CreateMarketClient(http);
        var pending = client.GetListingsAsync(default, 1, 50);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(() => client.GetCoinByIdAsync(default, 1));
        Assert.Equal(1, handler.Calls);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(2, handler.Calls);
    }

    [Theory]
    [InlineData("1", 1009)]
    [InlineData("1", 1010)]
    [InlineData("10", 1008)]
    [InlineData(null, 1008)]
    [InlineData("invalid", 1008)]
    public async Task ExhaustedQuotaOrInsufficientBudgetStopsImmediately(string? retryAfter, int code)
    {
        _settings.MaxRetries = 2;
        var body = $$$"""{"status":{"error_code":{{{code}}}}}""";
        var handler = new ScriptedMarketHandler(_ => Response(429, retryAfter, body));
        using var http = CreateClient(handler);
        await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(() =>
            CreateMarketClient(http).GetListingsAsync(default, 1, 50).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ConcurrentReadersShareOneRetrySequence()
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(call => call == 1 ? Response(503) : Response(200));
        using var http = CreateClient(handler);
        var client = CreateMarketClient(http);
        async Task<string?> Fetch()
        {
            await client.GetListingsAsync(default, 1, 50);
            return "success";
        }

        var first = _cache.GetAsync(Provider.CoinMarketCap, "list", Fetch, default);
        var second = _cache.GetAsync(Provider.CoinMarketCap, "list", Fetch, default);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("success", (await first)?.Value);
        Assert.Equal("success", (await second)?.Value);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task ExtendedCooldownStopsAnAlreadyScheduledRetry()
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(_ => Response(429, "2"));
        using var http = CreateClient(handler);
        var pending = CreateMarketClient(http).GetListingsAsync(default, 1, 50);
        _cache.StartCooldown(Provider.CoinMarketCap, "60");
        _clock.Advance(TimeSpan.FromSeconds(2));
        var error = await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(() => pending);
        Assert.Equal("58", error.RetryAfter);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task CallerCanCancelDuringBackoff()
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(_ => Response(500));
        using var http = CreateClient(handler);
        using var caller = new CancellationTokenSource();
        var pending = CreateMarketClient(http).GetListingsAsync(caller.Token, 1, 50);
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task TotalDeadlineIncludesEarlierAttemptsAndWaits()
    {
        _settings.MaxRetries = 2;
        _settings.TotalTimeout = TimeSpan.FromMilliseconds(500);
        var handler = new ScriptedMarketHandler(_ => Response(500));
        using var http = CreateClient(handler);
        var pending = CreateMarketClient(http).GetListingsAsync(default, 1, 50);
        _clock.Advance(TimeSpan.FromMilliseconds(310));
        Assert.Equal(2, handler.Calls);
        _clock.Advance(TimeSpan.FromMilliseconds(190));
        await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(() => pending.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(2, handler.Calls);
    }

    private static HttpClient CreateClient(HttpMessageHandler handler)
    {
        return new HttpClient(handler) { BaseAddress = new Uri("https://pro-api.coinmarketcap.com/v3/cryptocurrency/") };
    }

    [Fact]
    public async Task GetListingsAsync_ReturnsDeserializedCoins()
    {
        FakeHttpMessageHandler handler = new FakeHttpMessageHandler(HttpStatusCode.OK, """{"data":[{"id":1,"name":"Bitcoin","symbol":"BTC"}]}""");
        using var client = CreateClient(handler);
        CoinMarketCapClient coinMarketCapClient = CreateMarketClient(client);

        var listings = await coinMarketCapClient.GetListingsAsync(CancellationToken.None, 1 , 50);

        var coin = Assert.Single(listings.Data);
        Assert.Equal("BTC", coin.Symbol);
        Assert.Equal("Bitcoin", coin.Name);
        Assert.Equal(1, coin.Id);
    }

    [Fact]
    public async Task GetListingsAsync_ThrowsWhenProviderReturnsUnavailable()
    {
        FakeHttpMessageHandler handler = new FakeHttpMessageHandler(HttpStatusCode.ServiceUnavailable, """{"data":[{"id":1,"name":"Bitcoin","symbol":"BTC"}]}""");
        using var client = CreateClient(handler);
        CoinMarketCapClient coinMarketCapClient = CreateMarketClient(client);

        var exception = await Assert.ThrowsAsync<MarketDataProviderException>(async () =>
        {
            await coinMarketCapClient.GetListingsAsync(CancellationToken.None , 1 , 50);
        });

        var returnedException = Assert.IsType<HttpRequestException>(exception.InnerException);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, returnedException.StatusCode);
    }

    [Fact]
    public async Task GetListingsAsync_ThrowsWhenProviderReturnsInvalidJson()
    {
        FakeHttpMessageHandler handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "not valid json");
        using var client = CreateClient(handler);
        CoinMarketCapClient coinMarketCapClient = CreateMarketClient(client);

        var exception = await Assert.ThrowsAsync<MarketDataProviderException>(async () =>
        {
            await coinMarketCapClient.GetListingsAsync(CancellationToken.None, 1 , 50);
        });

        Assert.IsType<JsonException>(exception.InnerException);

   }

    [Theory]
    [InlineData(null, null)]
    [InlineData("120", "120")]
    [InlineData("Wed, 25 Nov 2026 12:00:00 GMT", "Wed, 25 Nov 2026 12:00:00 GMT")]
    [InlineData("invalid value", null)]
    public async Task GetListingsAsync_ReportsRateLimitWithOptionalRetryAfter(
        string? providerRetryAfter, string? expectedRetryAfter)
    {
        var handler = new FakeHttpMessageHandler(
            HttpStatusCode.TooManyRequests, "private provider detail", providerRetryAfter);
        using var client = CreateClient(handler);
        var marketClient = CreateMarketClient(client);

        var exception = await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(() =>
            marketClient.GetListingsAsync(CancellationToken.None, 1, 50));

        Assert.Equal(expectedRetryAfter, exception.RetryAfter);
    }

   [Fact]
   public async Task GetListingsAsync_ThrowsWhenProviderTimesOut()
   {
        SlowHttpMessageHandler slowHttpMessageHandler = new SlowHttpMessageHandler();
        using var client = CreateClient(slowHttpMessageHandler);
        client.Timeout = TimeSpan.FromMilliseconds(100);
        CoinMarketCapClient coinMarketCapClient = CreateMarketClient(client);
        var exception = await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(async () =>
        {
            await coinMarketCapClient.GetListingsAsync(CancellationToken.None , 1 , 50);
        });

        Assert.IsType<OperationCanceledException>(exception.InnerException, exactMatch: false);

   }

}
