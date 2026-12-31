using System.Net;
using backend.Infrastructure.Caching;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Infrastructure.ExternalApis.AlternativeMe;
using backend.Test.TestDoubles.Http;
using backend.Test.TestDoubles;

namespace backend.Test.Integration.Features.Markets;

public class MarketEndpointTests : IDisposable
{
    private const string ListUrl = "/api/market/coins";
    private const string DetailUrl = "/api/market/coins/1";
    private readonly RecordingLogger<CoinMarketCapClient> _marketLog = new();
    private readonly RecordingLogger<ProviderCache> _cacheLog = new();
    private readonly TestClock _clock = new();
    private readonly FakeCoinMarketCapHandler _provider = new();
    private readonly ApiWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private HttpMessageHandler? _providerHandler;

    // Provider-shaped JSON, kept separate from the test steps for readability.
    private const string CompleteCoin = """
        {"id":1,"name":"Bitcoin","symbol":"BTC","cmc_rank":1,
         "quote":[
           {"symbol":"EUR","price":55000,"market_cap":1100000000000,
            "volume_24h":40000000000,"percent_change_24h":1.5,"last_updated":"2026-11-20T15:00:00Z"},
           {"symbol":"USD","price":60000.50,"market_cap":1200000000000,
            "volume_24h":53000000000.25,"percent_change_24h":-6.12,"last_updated":"2026-11-20T18:41:03.017+02:00"}]}
        """;

    // Only the USD price is missing.
    private const string IncompleteCoin = """
        {"id":1027,"name":"Ethereum","symbol":"ETH","cmc_rank":2,
         "quote":[{"symbol":"USD","market_cap":200000000000,"volume_24h":10000000000,
                   "percent_change_24h":-2,"last_updated":"2026-11-20T16:41:03Z"}]}
        """;

    public MarketEndpointTests()
    {
        _factory = new ApiWebApplicationFactory(configureServices: services =>
        {
            services.AddSingleton<ILogger<CoinMarketCapClient>>(_marketLog);
            services.AddSingleton<ILogger<ProviderCache>>(_cacheLog);
            services.AddSingleton<TimeProvider>(_clock);
            services.Configure<MemoryCacheOptions>(options => options.Clock = _clock);
            services.Configure<CoinMarketCapOptions>(options =>
            {
                options.AttemptTimeout = TimeSpan.FromMilliseconds(100);
                options.InitialBackoff = TimeSpan.FromMilliseconds(10);
            });
            services.AddHttpClient<CoinMarketCapClient>()
                .ConfigurePrimaryHttpMessageHandler(() => _providerHandler ?? _provider);
            services.AddHttpClient<AlternativeMeClient>()
                .ConfigurePrimaryHttpMessageHandler(() => new FakeHttpMessageHandler(HttpStatusCode.OK,
                    """{"data":[{"value":"72","value_classification":"Greed","timestamp":"1704067200"}]}"""));
        });
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
    }

    [Fact]
    public async Task MonthlyQuotaBlocksFiveMissesWithoutAdditionalProviderAttempts()
    {
        _providerHandler = new ScriptedMarketHandler(call => call == 1
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("""{"status":{"error_code":1010,"error_message":"private-body"}}""")
            }
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":[""" + CompleteCoin + "]}")
            });

        for (var i = 0; i < 6; i++)
        {
            using var response = await _client.GetAsync(ListUrl);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }
        var handler = Assert.IsType<ScriptedMarketHandler>(_providerHandler);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(429, Assert.Single(_marketLog.Attempts).Fields["StatusCode"]);
        Assert.Contains(_marketLog.Events, e => e.Fields.GetValueOrDefault("Reason") is "MonthlyQuotaExceeded");
        Assert.Equal(5, _cacheLog.Events.Count(e => e.Fields.GetValueOrDefault("Reason") is "Cooldown"));
        Assert.All(_marketLog.Events, e =>
        {
            Assert.DoesNotContain("private-body", e.Message);
            Assert.DoesNotContain("fake-cmc-key", e.Message);
            Assert.Null(e.Exception);
        });

        _clock.Advance(60);
        await _client.GetStringAsync(ListUrl);
        await _client.GetStringAsync(DetailUrl);
        Assert.Equal(2, handler.Calls);
        Assert.Equal(handler.Calls, _marketLog.Attempts.Count());
        Assert.Equal("Success", _marketLog.Attempts.Last().Fields["Outcome"]);
        Assert.Equal("Hit", _cacheLog.Events.Last().Fields["CacheStatus"]);
        Assert.Equal("Quote", _cacheLog.Events.Last().Fields["Operation"]);
    }

    [Fact]
    public async Task RetainedListingAndDetailsRespectCooldownKeysAndAbsoluteDeadlines()
    {
        const string display = "?allowStale=true";
        var listing = await _client.GetStringAsync(ListUrl);
        var detail = await _client.GetStringAsync(DetailUrl);
        _clock.Advance(299);
        using var fresh = await _client.GetAsync(DetailUrl + display);
        Assert.Equal("HIT", fresh.Headers.GetValues("X-Cache").Single());
        _provider.Status = HttpStatusCode.TooManyRequests;
        _provider.RetryAfter = "700";
        _clock.Advance(1);

        async Task CheckStale(string url, string original)
        {
            using var response = await _client.GetAsync(url + display);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("STALE", response.Headers.GetValues("X-Cache").Single());
            Assert.Equal("0", response.Headers.GetValues("X-Cache-Expires-In").Single());
            Assert.Equal(original, await response.Content.ReadAsStringAsync());
        }

        await CheckStale(ListUrl, listing);
        await CheckStale(DetailUrl, detail);
        Assert.Equal(2, _cacheLog.Events.Count(e => e.Fields.GetValueOrDefault("CacheStatus") is "Stale"));
        foreach (var url in new[] { DetailUrl, ListUrl, ListUrl + display + "&page=2",
            ListUrl + display + "&limit=1", ListUrl + "/2" + display })
        {
            using var blocked = await _client.GetAsync(url);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
        }
        _clock.Advance(599);
        await CheckStale(ListUrl, listing);
        await CheckStale(DetailUrl, detail);
        _clock.Advance(1);
        foreach (var url in new[] { ListUrl, DetailUrl })
        {
            using var expired = await _client.GetAsync(url + display);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, expired.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(100), expired.Headers.RetryAfter?.Delta);
        }
        Assert.Equal(2, _provider.Calls);
    }

    [Fact]
    public async Task StaleResponsesStillOpenCircuitAndRecoveryReplacesQuotes()
    {
        const string display = "?allowStale=true";
        await _client.GetStringAsync(ListUrl);
        _clock.Advance(300);
        _provider.Status = HttpStatusCode.ServiceUnavailable;
        for (var i = 0; i < 3; i++)
        {
            using var failed = await _client.GetAsync(DetailUrl + display);
            Assert.Equal("STALE", failed.Headers.GetValues("X-Cache").Single());
        }
        using var open = await _client.GetAsync(ListUrl + display);
        Assert.Equal("STALE", open.Headers.GetValues("X-Cache").Single());
        var sentiment = await _client.GetFromJsonAsync<JsonElement>("/api/market/sentiment");
        Assert.True(sentiment.GetProperty("data").GetProperty("isAvailable").GetBoolean());
        Assert.Equal(10, _provider.Calls);

        _clock.Advance(30);
        _provider.Status = HttpStatusCode.OK;
        _provider.LastUpdated = "2026-01-01T00:05:30Z";
        using var recovered = await _client.GetAsync(ListUrl + display);
        Assert.Equal("MISS", recovered.Headers.GetValues("X-Cache").Single());
        using var quote = await _client.GetAsync(DetailUrl);
        Assert.Equal("HIT", quote.Headers.GetValues("X-Cache").Single());
        var json = await quote.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(_clock.UtcNow, json.GetProperty("data").GetProperty("lastUpdatedUtc").GetDateTimeOffset());
        Assert.Equal(11, _provider.Calls);
    }

    [Fact]
    public async Task RetainedQuoteCannotMaskCredentialsInvalidDataOrMissingCoin()
    {
        const string url = DetailUrl + "?allowStale=true";
        await _client.GetStringAsync(url);
        _clock.Advance(300);
        _provider.Status = HttpStatusCode.Unauthorized;
        Assert.Equal(HttpStatusCode.BadGateway, (await _client.GetAsync(url)).StatusCode);
        _provider.Status = HttpStatusCode.OK;
        _provider.LastUpdated = "invalid";
        Assert.Equal(HttpStatusCode.BadGateway, (await _client.GetAsync(url)).StatusCode);
        _provider.Id = 2;
        _provider.LastUpdated = "2026-01-01T00:05:00Z";
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(url)).StatusCode);
        _provider.Status = HttpStatusCode.BadGateway;
        Assert.Equal(HttpStatusCode.BadGateway, (await _client.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task OpenCircuitBlocksOnlyMarketMissesUntilRecovery()
    {
        await _client.GetStringAsync(ListUrl);
        _provider.Status = HttpStatusCode.ServiceUnavailable;
        for (var page = 2; page <= 4; page++)
        {
            using var failed = await _client.GetAsync($"{ListUrl}?page={page}");
            Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
        }
        Assert.Equal(10, _provider.Calls); // One success and three exhausted retry sequences.

        _clock.Advance(7);
        using var rejected = await _client.GetAsync($"{ListUrl}/2");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, rejected.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(23), rejected.Headers.RetryAfter?.Delta);
        Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
        using var cached = await _client.GetAsync(DetailUrl);
        Assert.Equal("HIT", cached.Headers.GetValues("X-Cache").Single());
        var sentiment = await _client.GetFromJsonAsync<JsonElement>("/api/market/sentiment");
        Assert.True(sentiment.GetProperty("data").GetProperty("isAvailable").GetBoolean());
        Assert.Equal(10, _provider.Calls);

        _clock.Advance(23);
        _provider.Status = HttpStatusCode.OK;
        _provider.Id = 2;
        await _client.GetStringAsync($"{ListUrl}/2");
        await _client.GetStringAsync($"{ListUrl}?page=2");
        Assert.Equal(12, _provider.Calls);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Theory]
    [InlineData(ListUrl, "listings/latest")]
    [InlineData(DetailUrl, "quotes/latest")]
    public async Task Market_AuthenticatesOnlyInProviderHeader(string url, string operation)
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(CompleteCoin));
        _providerHandler = handler;

        using var response = await _client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(handler.ReceivedFakeMarketKey);
        Assert.NotNull(handler.LastRequestUri);
        Assert.Equal($"https://pro-api.coinmarketcap.com/v3/cryptocurrency/{operation}",
            handler.LastRequestUri.GetLeftPart(UriPartial.Path));
        Assert.DoesNotContain("fake-cmc-key", handler.LastRequestUri.Query);
        Assert.False(response.Headers.Contains("X-CMC_PRO_API_KEY"));
        Assert.DoesNotContain("fake-cmc-key", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Market_InvalidCredentialsReturnSafeProviderError()
    {
        _providerHandler = new FakeHttpMessageHandler(HttpStatusCode.Unauthorized, "Rejected fake-cmc-key");
        using var response = await _client.GetAsync(ListUrl);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.DoesNotContain("fake-cmc-key", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetMarket_ReturnsMappedCoins()
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(CompleteCoin));
        _providerHandler = handler;

        // Act
        using var response = await _client.GetAsync("/api/market/coins");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var coin = Assert.Single(json.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(1, coin.GetProperty("id").GetInt32());
        Assert.Equal("Bitcoin", coin.GetProperty("name").GetString());
        Assert.Equal("BTC", coin.GetProperty("symbol").GetString());
        Assert.Equal(60000.50m, coin.GetProperty("priceUsd").GetDecimal());
        Assert.Equal(1, coin.GetProperty("rank").GetInt32());
        Assert.Equal(1200000000000m, coin.GetProperty("marketCapUsd").GetDecimal());
        Assert.Equal(53000000000.25m, coin.GetProperty("volume24hUsd").GetDecimal());
        Assert.Equal(-6.12m, coin.GetProperty("change24hPercent").GetDecimal());
        var updated = coin.GetProperty("lastUpdatedUtc").GetDateTimeOffset();
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 16, 41, 3, 17, TimeSpan.Zero), updated);
        Assert.Equal(TimeSpan.Zero, updated.Offset);
        Assert.False(coin.TryGetProperty("quote", out _));
        var query = QueryHelpers.ParseQuery(handler.LastRequestUri!.Query);
        Assert.Equal("1", query["start"].ToString());
        Assert.Equal("50", query["limit"].ToString());
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(1, 50, 1)]
    [InlineData(2, 10, 11)]
    [InlineData(101, 10, 1001)]
    [InlineData(42949673, 50, 2147483601)]
    public async Task GetMarket_PassesPaginationToProvider(int page, int limit, int expectedStart)
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings());
        _providerHandler = handler;

        // Act
        using var response = await _client.GetAsync($"/api/market/coins?page={page}&limit={limit}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(handler.LastRequestUri);
        var query = QueryHelpers.ParseQuery(handler.LastRequestUri.Query);
        Assert.Equal(expectedStart.ToString(), query["start"].ToString());
        Assert.Equal(limit.ToString(), query["limit"].ToString());
        Assert.Equal("USD", query["convert"].ToString());
    }

    [Theory]
    [InlineData("page=0&limit=10", "Page")]
    [InlineData("page=-1&limit=10", "Page")]
    [InlineData("page=1&limit=0", "Limit")]
    [InlineData("page=1&limit=-1", "Limit")]
    [InlineData("page=1&limit=51", "Limit")]
    [InlineData("page=abc&limit=10", "Page")]
    [InlineData("page=1&limit=abc", "Limit")]
    [InlineData("page=42949674&limit=50", "Page")]
    [InlineData("page=2147483647&limit=50", "Page")]
    public async Task GetMarket_Returns400WithoutCallingProviderForInvalidPagination(
        string query, string propertyName)
    {
        // Arrange
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings());
        _providerHandler = handler;

        // Act
        using var response = await _client.GetAsync($"/api/market/coins?{query}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(400, json.RootElement.GetProperty("status").GetInt32());
        var errors = json.RootElement.GetProperty("errors").GetProperty(propertyName);
        Assert.NotEmpty(errors.EnumerateArray());
        Assert.Null(handler.LastRequestUri);
    }

    [Fact]
    public async Task GetMarket_OmitsIncompleteCoins()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(IncompleteCoin, CompleteCoin));
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var coin = Assert.Single(json.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(JsonValueKind.Object, coin.ValueKind);
        Assert.Equal(1, coin.GetProperty("id").GetInt32());
        Assert.Equal("BTC", coin.GetProperty("symbol").GetString());
        Assert.Equal(60000.50m, coin.GetProperty("priceUsd").GetDecimal());
    }

    [Fact]
    public async Task GetMarket_ReturnsEmptyArrayWhenAllCoinsAreIncomplete()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(IncompleteCoin));
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Empty(json.RootElement.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task RecoveredListingIsAuthenticatedOnEveryAttemptAndPopulatesDetails()
    {
        var handler = new ScriptedMarketHandler(call => call switch
        {
            1 => throw new HttpRequestException("Temporary connection failure"),
            2 => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Listings(CompleteCoin)) }
        });
        _providerHandler = handler;
        await _client.GetStringAsync(ListUrl);
        using var detail = await _client.GetAsync(DetailUrl);

        Assert.Equal("HIT", detail.Headers.GetValues("X-Cache").Single());
        Assert.Equal(3, handler.Calls);
        Assert.True(handler.AllRequestsAuthenticated);
    }

    [Fact]
    public async Task GetMarket_Returns502WhenProviderIsUnavailable()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.ServiceUnavailable, "private provider detail");
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins");

        await AssertProblemResponse(response, HttpStatusCode.BadGateway, "Market data provider is unavailable.");
    }

    [Fact]
    public async Task GetMarket_Returns502WhenProviderJsonIsInvalid()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, "not valid json");
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins");

        await AssertProblemResponse(response, HttpStatusCode.BadGateway, "Market data provider is unavailable.");
    }

    [Fact]
    public async Task GetMarket_Returns504WhenProviderTimesOut()
    {
        var slow = new SlowHttpMessageHandler();
        _providerHandler = slow;

        using var response = await _client.GetAsync("/api/market/coins");

        await AssertProblemResponse(response, HttpStatusCode.GatewayTimeout, "Market data provider timed out.");
        Assert.Equal(3, slow.Calls);
    }

    [Fact]
    public async Task GetMarket_Returns500WhenUnexpectedErrorOccurs()
    {
        _providerHandler = new UnexpectedFailureHandler();

        using var response = await _client.GetAsync("/api/market/coins");

        await AssertProblemResponse(response, HttpStatusCode.InternalServerError, "An unexpected error occurred.");
    }

    [Fact]
    public async Task GetCoinById_ReturnsCoinUsingIdRatherThanRank()
    {
        // Arrange: this coin has ID 2 and a different market rank.
        var litecoin = CompleteCoin.Replace("\"id\":1", "\"id\":2")
            .Replace("Bitcoin", "Litecoin").Replace("BTC", "LTC")
            .Replace("\"cmc_rank\":1", "\"cmc_rank\":12");
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(litecoin));
        _providerHandler = handler;

        // Act
        using var response = await _client.GetAsync("/api/market/coins/2");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var coin = json.RootElement.GetProperty("data");
        Assert.Equal(2, coin.GetProperty("id").GetInt32());
        Assert.Equal("LTC", coin.GetProperty("symbol").GetString());
        Assert.Equal(12, coin.GetProperty("rank").GetInt32());
        Assert.NotNull(handler.LastRequestUri);
        Assert.EndsWith("/cryptocurrency/quotes/latest", handler.LastRequestUri.AbsolutePath);
        var query = QueryHelpers.ParseQuery(handler.LastRequestUri.Query);
        Assert.Equal("2", query["id"].ToString());
        Assert.Equal("USD", query["convert"].ToString());
        Assert.Equal("true", query["skip_invalid"].ToString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetCoinById_RejectsInvalidIdWithoutCallingProvider(int id)
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings());
        _providerHandler = handler;

        using var response = await _client.GetAsync($"/api/market/coins/{id}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("Id", out _));
        Assert.Null(handler.LastRequestUri);
    }

    [Fact]
    public async Task GetCoinById_Returns404WhenCoinIsAbsent()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings());
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins/99999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetCoinById_Returns502WhenProviderFails()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.ServiceUnavailable, "unavailable");
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins/1");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task CanonicalMarketRoutes_ReturnListingAndCoin()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(CompleteCoin));
        _providerHandler = handler;

        using var listing = await _client.GetAsync("/api/market/coins?page=1&limit=50");
        using var detail = await _client.GetAsync("/api/market/coins/1");

        Assert.Equal(HttpStatusCode.OK, listing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using var listingJson = JsonDocument.Parse(await listing.Content.ReadAsStringAsync());
        using var detailJson = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
        Assert.Single(listingJson.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(1, detailJson.RootElement.GetProperty("data").GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task GetCoinById_Returns502WhenCoinDataIsIncomplete()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(IncompleteCoin));
        _providerHandler = handler;

        using var response = await _client.GetAsync("/api/market/coins/1027");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task OpenApi_IncludesMarketRoutesAndPagination()
    {
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings());
        _providerHandler = handler;

        using var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = json.RootElement.GetProperty("paths");
        var listing = paths.GetProperty("/api/Market/coins").GetProperty("get");
        var detail = paths.GetProperty("/api/Market/coins/{id}").GetProperty("get");
        var queryNames = listing.GetProperty("parameters").EnumerateArray()
            .Select(parameter => parameter.GetProperty("name").GetString()).ToList();
        Assert.Contains("Page", queryNames);
        Assert.Contains("Limit", queryNames);
        Assert.Contains(detail.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "id"
                && parameter.GetProperty("in").GetString() == "path");
        Assert.Null(handler.LastRequestUri);
    }

    [Theory]
    [InlineData("/api/market/coins", null)]
    [InlineData("/api/market/coins", "120")]
    [InlineData("/api/market/coins/1", null)]
    [InlineData("/api/market/coins/1", "Wed, 25 Nov 2026 12:00:00 GMT")]
    public async Task Market_Returns503WhenProviderRateLimits(string url, string? retryAfter)
    {
        var handler = new FakeHttpMessageHandler(
            HttpStatusCode.TooManyRequests, "private provider detail", retryAfter);
        _providerHandler = handler;

        using var response = await _client.GetAsync(url);

        await AssertProblemResponse(response, HttpStatusCode.ServiceUnavailable,
            "Market data is temporarily unavailable. Please try again later.");
        Assert.Equal(retryAfter, response.Headers.RetryAfter?.ToString());
        Assert.Equal(retryAfter is not null, response.Headers.Contains("Retry-After"));
    }

    [Theory]
    [InlineData(ListUrl)]
    [InlineData(DetailUrl)]
    public async Task QuotesExpireAfterFiveMinutesEvenWithCacheHits(string url)
    {
        using var first = await _client.GetAsync(url);
        Assert.Equal("MISS", first.Headers.GetValues("X-Cache").Single());
        Assert.Equal("300", first.Headers.GetValues("X-Cache-Expires-In").Single());
        _clock.Advance(299);
        using var other = ApiWebApplicationFactory.CreateApiClient(_factory);
        using var hit = await other.GetAsync(url);
        Assert.Equal("HIT", hit.Headers.GetValues("X-Cache").Single());
        Assert.Equal("1", hit.Headers.GetValues("X-Cache-Expires-In").Single());
        Assert.Equal(await first.Content.ReadAsStringAsync(), await hit.Content.ReadAsStringAsync());
        Assert.Equal(1, _provider.Calls);

        _clock.Advance(1);
        _provider.Status = HttpStatusCode.BadGateway;
        using var failed = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
        Assert.False(failed.Headers.Contains("X-Cache"));
        Assert.False(failed.Headers.Contains("X-Cache-Expires-In"));
        Assert.Equal(4, _provider.Calls); // Initial fill and three attempts after expiry.
        _provider.Status = HttpStatusCode.OK;
        using var recovered = await _client.GetAsync(url);
        Assert.Equal("MISS", recovered.Headers.GetValues("X-Cache").Single());
        Assert.Equal("300", recovered.Headers.GetValues("X-Cache-Expires-In").Single());
        Assert.Equal(await first.Content.ReadAsStringAsync(), await recovered.Content.ReadAsStringAsync());
        Assert.Equal(5, _provider.Calls);
    }

    [Fact]
    public async Task KeysSeparatePagesLimitsAndCoinIds()
    {
        await _client.GetStringAsync(ListUrl);
        await _client.GetStringAsync(ListUrl + "?page=1&limit=50");
        await _client.GetStringAsync(ListUrl + "?page=2&limit=50");
        await _client.GetStringAsync(ListUrl + "?page=2&limit=10");
        await _client.GetStringAsync(DetailUrl);
        _provider.Id = 2;
        await _client.GetStringAsync(ListUrl + "/2");
        Assert.Equal(4, _provider.Calls);
    }

    [Fact]
    public async Task ListingCachesEveryValidCoinButSkipsIncompleteQuotes()
    {
        var second = CompleteCoin.Replace("\"id\":1", "\"id\":2");
        _providerHandler = new FakeHttpMessageHandler(HttpStatusCode.OK, Listings(CompleteCoin, second, IncompleteCoin));
        var listing = await _client.GetFromJsonAsync<JsonElement>(ListUrl);
        var coins = listing.GetProperty("data");
        Assert.Equal(2, coins.GetArrayLength());

        foreach (var coin in coins.EnumerateArray())
        {
            var id = coin.GetProperty("id").GetInt32();
            using var detail = await _client.GetAsync($"{ListUrl}/{id}");
            Assert.Equal("HIT", detail.Headers.GetValues("X-Cache").Single());
            var body = await detail.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(coin.GetRawText(), body.GetProperty("data").GetRawText());
        }

        using var incomplete = await _client.GetAsync(ListUrl + "/1027");
        Assert.Equal(HttpStatusCode.BadGateway, incomplete.StatusCode);
        Assert.False(incomplete.Headers.Contains("X-Cache"));
    }

    [Fact]
    public async Task ListedCoinRemainsAvailableDuringCooldownUntilTheListingExpires()
    {
        await _client.GetStringAsync(ListUrl);
        _clock.Advance(290);
        await _client.GetStringAsync(ListUrl);
        _provider.Status = HttpStatusCode.TooManyRequests;
        using var unlisted = await _client.GetAsync(ListUrl + "/2");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unlisted.StatusCode);

        using var listed = await _client.GetAsync(DetailUrl);
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.Equal("HIT", listed.Headers.GetValues("X-Cache").Single());
        Assert.Equal("10", listed.Headers.GetValues("X-Cache-Expires-In").Single());
        _clock.Advance(10);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(DetailUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(ListUrl)).StatusCode);
        Assert.Equal(2, _provider.Calls);
    }

    [Theory]
    [InlineData("2025-12-31T23:59:00Z", "240", "2026-01-01T00:00:00Z")]
    [InlineData("2026-01-01T00:01:00Z", "300", "2026-01-01T00:01:00Z")]
    public async Task ListingKeepsTheNewestIndividualQuote(string listingTime, string ttl, string expectedTime)
    {
        await _client.GetStringAsync(DetailUrl);
        _clock.Advance(60);
        _provider.LastUpdated = listingTime;
        await _client.GetStringAsync(ListUrl);

        using var detail = await _client.GetAsync(DetailUrl);
        Assert.Equal("HIT", detail.Headers.GetValues("X-Cache").Single());
        Assert.Equal(ttl, detail.Headers.GetValues("X-Cache-Expires-In").Single());
        var body = await detail.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(DateTimeOffset.Parse(expectedTime), body.GetProperty("data").GetProperty("lastUpdatedUtc").GetDateTimeOffset());
        Assert.Equal(2, _provider.Calls);
    }

    [Theory]
    [InlineData("90", 90)]
    [InlineData(null, 60)]
    [InlineData("invalid", 60)]
    [InlineData("Thu, 01 Jan 2026 00:02:00 GMT", 120)]
    public async Task CooldownBlocksMissesAcrossEndpointsButAllowsHits(string? retryAfter, int seconds)
    {
        var hit = await _client.GetStringAsync(DetailUrl);
        _provider.Status = HttpStatusCode.TooManyRequests;
        _provider.RetryAfter = retryAfter;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(ListUrl)).StatusCode);
        _provider.Status = HttpStatusCode.OK;
        _clock.Advance(seconds - 1);
        Assert.Equal(hit, await _client.GetStringAsync(DetailUrl));
        var limited = await _client.GetAsync(ListUrl + "/2");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, limited.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(1), limited.Headers.RetryAfter?.Delta);
        Assert.Equal(2, _provider.Calls);

        _clock.Advance(1);
        await _client.GetStringAsync(ListUrl);
        Assert.Equal(3, _provider.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task InvalidProviderIdsAreFilteredAndNotCached(int? id)
    {
        _provider.Id = id;
        var response = await _client.GetFromJsonAsync<JsonElement>(ListUrl);
        Assert.Empty(response.GetProperty("data").EnumerateArray());
        _provider.Id = 1;
        response = await _client.GetFromJsonAsync<JsonElement>(ListUrl);
        Assert.Single(response.GetProperty("data").EnumerateArray());
        Assert.Equal(2, _provider.Calls);
    }

    [Fact]
    public async Task MissingCoinIsNotCached()
    {
        _provider.Id = 2;
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(DetailUrl)).StatusCode);
        _provider.Id = 1;
        await _client.GetStringAsync(DetailUrl);
        Assert.Equal(2, _provider.Calls);
    }

    private static string Listings(params string[] coins)
    {
        return "{\"data\":[" + string.Join(",", coins) + "]}";
    }

    private static async Task AssertProblemResponse(HttpResponseMessage response, HttpStatusCode status, string title)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(body);
        Assert.Equal((int)status, json.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, json.RootElement.GetProperty("title").GetString());
        Assert.DoesNotContain("private provider detail", body);
        Assert.False(json.RootElement.TryGetProperty("exception", out _));
        Assert.False(json.RootElement.TryGetProperty("detail", out _));
    }

    private sealed class UnexpectedFailureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("private provider detail");
        }
    }
}
