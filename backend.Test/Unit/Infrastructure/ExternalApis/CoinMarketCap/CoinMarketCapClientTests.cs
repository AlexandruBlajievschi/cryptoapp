using System.Net;
using backend.Features.Markets;
using backend.Features.Markets.Contracts;
using System.Text.Json;
using backend.Test.TestDoubles;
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
    private readonly RecordingLogger<CoinMarketCapClient> _log = new();
    private readonly MemoryCache _memory = new(new MemoryCacheOptions());
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly CoinMarketCapOptions _settings = new()
    {
        TotalTimeout = TimeSpan.FromSeconds(10),
        AttemptTimeout = TimeSpan.FromSeconds(3),
        InitialBackoff = TimeSpan.FromMilliseconds(250),
        MaxRetries = 0,
        CircuitFailureThreshold = 3,
        CircuitBreakDuration = TimeSpan.FromSeconds(30)
    };
    private readonly ProviderCache _cache;

    public CoinMarketCapClientTests()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ProviderCache:RateLimitCooldown"] = "00:01:00",
            ["ProviderCache:CoinMarketCap"] = "00:05:00",
            ["ProviderCache:CoinMarketCapStaleWindow"] = "00:10:00"
        }).Build();
        _cache = new ProviderCache(_memory, config, _clock, new RecordingLogger<ProviderCache>());
    }

    public void Dispose() => _memory.Dispose();

    [Fact]
    public void CircuitSettingsRequirePositiveLimits()
    {
        Assert.True(_settings.HasValidCircuitSettings());
        _settings.CircuitFailureThreshold = 0;
        Assert.False(_settings.HasValidCircuitSettings());
        _settings.CircuitFailureThreshold = 1;
        _settings.CircuitBreakDuration = TimeSpan.Zero;
        Assert.False(_settings.HasValidCircuitSettings());
    }

    [Fact]
    public async Task SuccessResetsTimeoutCountAndFailedProbeRestartsBreak()
    {
        var handler = new ScriptedMarketHandler(call => call is 3 or 8
            ? Response(200) : throw new TaskCanceledException("Provider timeout"));
        using var http = CreateClient(handler);
        var client = CreateMarketClient(http);
        Task Fetch() => client.GetListingsAsync(default, 1, 50);

        await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(Fetch);
        await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(Fetch);
        await Fetch();
        for (var i = 0; i < 3; i++)
            await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(Fetch);

        await Assert.ThrowsAsync<MarketCircuitOpenException>(Fetch);
        _clock.Advance(TimeSpan.FromSeconds(30));
        await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(Fetch);
        _clock.Advance(TimeSpan.FromSeconds(29));
        await Assert.ThrowsAsync<MarketCircuitOpenException>(Fetch);
        Assert.Equal(7, handler.Calls);
        Assert.Equal(handler.Calls, _log.Attempts.Count());
        Assert.Equal(2, _log.Events.Count(e => e.Fields.GetValueOrDefault("Reason") is "CircuitOpen"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Fetch();
    }

    [Fact]
    public async Task SharedFailedFetchCountsOnceAndOpenCircuitStopsPendingRetries()
    {
        _settings.CircuitFailureThreshold = 2;
        _settings.MaxRetries = 1;
        var handler = new ScriptedMarketHandler(call => Response(call == 4 ? 501 : 500));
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
        await Assert.ThrowsAsync<MarketDataProviderException>(() => first);
        await Assert.ThrowsAsync<MarketDataProviderException>(() => second);
        Assert.Equal(2, handler.Calls);

        var retrying = Fetch();
        await Assert.ThrowsAsync<MarketDataProviderException>(Fetch); // 501 opens without retry.
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<MarketCircuitOpenException>(() => retrying);
        Assert.Equal(4, handler.Calls);
    }

    [Fact]
    public async Task OnlyOneProbeRunsAndCancellationReleasesItsSlot()
    {
        _settings.CircuitFailureThreshold = 1;
        _settings.MaxRetries = 1;
        var handler = new ScriptedMarketHandler(call => Response(call switch { 1 => 501, 2 => 500, _ => 200 }));
        using var http = CreateClient(handler);
        var client = CreateMarketClient(http);
        await Assert.ThrowsAsync<MarketDataProviderException>(() => client.GetListingsAsync(default, 1, 50));
        _clock.Advance(TimeSpan.FromSeconds(30));
        using var caller = new CancellationTokenSource();
        var probe = client.GetListingsAsync(caller.Token, 1, 50);
        await Assert.ThrowsAsync<MarketCircuitOpenException>(() => client.GetCoinByIdAsync(default, 1));
        Assert.Equal(2, handler.Calls);
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => probe);
        await client.GetListingsAsync(default, 1, 50);
        Assert.Equal(3, handler.Calls);
    }

    [Fact]
    public async Task LateSuccessCannotCloseANewerBreak()
    {
        _settings.CircuitFailureThreshold = 1;
        var handler = new DelayedSuccessHandler();
        using var http = CreateClient(handler);
        var client = CreateMarketClient(http);
        var pending = client.GetListingsAsync(default, 1, 50);
        await Assert.ThrowsAsync<MarketDataProviderException>(() => client.GetCoinByIdAsync(default, 1));
        handler.Release.SetResult(Response(200));
        await pending;
        await Assert.ThrowsAsync<MarketCircuitOpenException>(() => client.GetCoinByIdAsync(default, 1));
    }

    private sealed class PendingQuoteHandler : HttpMessageHandler
    {
        public int Calls;
        public TaskCompletionSource<HttpResponseMessage> Release { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            return Release.Task.WaitAsync(token);
        }
    }

    [Theory]
    [InlineData("connection")]
    [InlineData("timeout")]
    [InlineData("expired")]
    [InlineData("cancelled")]
    public async Task SharedRefreshAppliesFallbackOnlyToEligibleDisplayReader(string scenario)
    {
        var handler = new PendingQuoteHandler();
        using var http = CreateClient(handler);
        var market = new MarketService(CreateMarketClient(http), _cache, new RecordingLogger<MarketService>());
        var coin = new CoinDto
        {
            Id = 1, Name = "Test", Symbol = "T", Rank = 1, PriceUsd = 2,
            MarketCapUsd = 50, Volume24hUsd = 1, Change24hPercent = 0, LastUpdatedUtc = _clock.GetUtcNow()
        };
        _cache.Set(Provider.CoinMarketCap, "coin:1", coin, _clock.GetUtcNow().AddMinutes(5));
        _clock.Advance(TimeSpan.FromSeconds(899));
        using var caller = new CancellationTokenSource();
        var strict = market.GetCoinByIdAsync(default, 1);
        var display = market.GetCoinForDisplayAsync(caller.Token, 1, true);
        if (scenario == "expired") _clock.Advance(TimeSpan.FromSeconds(1));
        if (scenario == "cancelled") caller.Cancel();
        if (scenario == "timeout") handler.Release.SetException(new TaskCanceledException());
        else handler.Release.SetException(new HttpRequestException(HttpRequestError.ConnectionError));

        await Assert.ThrowsAnyAsync<MarketDataProviderException>(() => strict);
        if (scenario == "expired")
            await Assert.ThrowsAsync<MarketDataProviderException>(() => display);
        else if (scenario == "cancelled")
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => display);
        else
        {
            var result = await display;
            Assert.NotNull(result);
            Assert.Equal(CacheStatus.Stale, result.Status);
            Assert.Same(coin, result.Value);
        }
        Assert.Equal(1, handler.Calls);
    }

    private sealed class DelayedSuccessHandler : HttpMessageHandler
    {
        public TaskCompletionSource<HttpResponseMessage> Release { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            request.RequestUri!.AbsolutePath.EndsWith("listings/latest", StringComparison.Ordinal)
                ? Release.Task.WaitAsync(token) : Task.FromResult(Response(503));
    }

    [Fact]
    public async Task CredentialsMalformedJsonAndRateLimitsDoNotOpenCircuit()
    {
        _settings.CircuitFailureThreshold = 1;
        var handler = new ScriptedMarketHandler(call => call switch
        {
            1 => Response(401),
            2 => Response(200, body: "{"),
            3 => Response(429, "2"),
            _ => Response(200)
        });
        using var http = CreateClient(handler);
        var client = CreateMarketClient(http);
        Task Fetch() => client.GetListingsAsync(default, 1, 50);
        await Assert.ThrowsAsync<MarketDataProviderException>(Fetch);
        await Assert.ThrowsAsync<MarketDataProviderException>(Fetch);
        await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(Fetch);
        await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(Fetch);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await Fetch();
        Assert.Equal(4, handler.Calls);
    }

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
        new(client, _cache, _clock, Options.Create(_settings),
            new CoinMarketCapCircuitBreaker(_clock, Options.Create(_settings)), _log);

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
        Assert.Equal(status, Assert.Single(_log.Attempts).Fields["StatusCode"]);
        var failure = Assert.Single(_log.Events, e => e.Name == "ProviderFailure");
        Assert.Equal(status == 200 ? "InvalidPayload" : "RequestFailed", failure.Fields["Reason"]);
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
    [InlineData(null, 1010)]
    [InlineData("120", 1009)]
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
        Assert.Equal(429, Assert.Single(_log.Attempts).Fields["StatusCode"]);
        var expected = code switch
        {
            1009 => "DailyQuotaExceeded",
            1010 => "MonthlyQuotaExceeded",
            _ => "RateLimited"
        };
        Assert.Equal(expected, Assert.Single(_log.Events, e => e.Name == "ProviderFailure").Fields["Reason"]);
    }

    [Fact]
    public async Task QuotaResponseWithByteOrderMarkStillPreventsRetry()
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(_ => Response(429, "1",
            "\uFEFF" + """{"status":{"error_code":1010}}"""));
        using var http = CreateClient(handler);
        await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(() =>
            CreateMarketClient(http).GetListingsAsync(default, 1, 50).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(1, handler.Calls);
        Assert.Contains(_log.Events, e => e.Fields.GetValueOrDefault("Reason") is "MonthlyQuotaExceeded");
    }

    [Fact]
    public async Task LogsOneTimedAttemptPerSendWithoutHeadersOrProviderDetails()
    {
        _settings.MaxRetries = 2;
        var handler = new ScriptedMarketHandler(call => call < 3
            ? Response(500, body: "private-body") : Response(200));
        using var http = CreateClient(handler);
        http.DefaultRequestHeaders.Add("X-CMC_PRO_API_KEY", "private-key");
        var pending = CreateMarketClient(http).GetListingsAsync(default, 1, 50);
        _clock.Advance(TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await pending.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(3, handler.Calls);
        Assert.Equal(handler.Calls, _log.Attempts.Count());
        Assert.Equal(new[] { 1, 2, 3 }, _log.Attempts.Select(e => (int)e.Fields["Attempt"]!));
        Assert.Equal(new[] { 500, 500, 200 }, _log.Attempts.Select(e => (int)e.Fields["StatusCode"]!));
        Assert.All(_log.Events, e =>
        {
            Assert.Equal(Provider.CoinMarketCap, e.Fields["Provider"]);
            Assert.Equal("Listings", e.Fields["Operation"]);
            Assert.True(Assert.IsType<double>(e.Fields["DurationMs"]) >= 0);
            Assert.Null(e.Exception);
            Assert.DoesNotContain("private-", e.Message);
            Assert.DoesNotContain("https://", e.Message);
            Assert.DoesNotContain(e.Fields.Values, value => value?.ToString()?.Contains("private-") == true);
        });
    }

    [Fact]
    public async Task CallerCancellationIsNotLoggedAsTimeout()
    {
        using var http = CreateClient(new PendingQuoteHandler());
        using var caller = new CancellationTokenSource();
        var pending = CreateMarketClient(http).GetCoinByIdAsync(caller.Token, 1);
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal("Cancelled", Assert.Single(_log.Events).Fields["Outcome"]);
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
