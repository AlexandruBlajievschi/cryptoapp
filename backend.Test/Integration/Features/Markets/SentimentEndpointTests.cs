using System.Net;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using backend.Infrastructure.ExternalApis.AlternativeMe;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Test.TestDoubles.Http;
using Microsoft.Extensions.Caching.Memory;
using backend.Test.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Markets;

public class SentimentEndpointTests : IDisposable
{
    private const string Url = "/api/market/sentiment";
    private const string Reading = """
        {"data":[{"value":"72","value_classification":"Greed","timestamp":"1704067200"}],
         "metadata":{"error":null}}
        """;

    private readonly ApiWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly RecordingLogger<AlternativeMeClient> _log = new();
    private readonly TestClock _clock = new();
    private readonly FakeCoinMarketCapHandler _coins = new();
    private readonly ProviderHandler _provider = new();

    public SentimentEndpointTests()
    {
        _factory = new ApiWebApplicationFactory(configureServices: services =>
        {
            services.AddSingleton<ILogger<AlternativeMeClient>>(_log);
            services.AddSingleton<TimeProvider>(_clock);
            services.Configure<MemoryCacheOptions>(options => options.Clock = _clock);
            services.AddHttpClient<CoinMarketCapClient>().ConfigurePrimaryHttpMessageHandler(() => _coins);
            services.AddHttpClient<AlternativeMeClient>(client => client.Timeout = TimeSpan.FromMilliseconds(250))
                .ConfigurePrimaryHttpMessageHandler(() => _provider);
        });
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task GetSentiment_MapsLatestReadingAndReusesIt()
    {
        var data = await GetDataAsync();
        Assert.Equal("https://api.alternative.me/fng/", _provider.LastUrl);
        Assert.True(data.GetProperty("isAvailable").GetBoolean());
        Assert.Equal(72, data.GetProperty("score").GetInt32());
        Assert.Equal("Greed", data.GetProperty("classification").GetString());
        Assert.Equal(DateTimeOffset.Parse("2024-01-01T00:00:00Z"), data.GetProperty("timestamp").GetDateTimeOffset());

        var cached = await GetDataAsync();
        Assert.Equal(data.GetRawText(), cached.GetRawText());
        Assert.Equal(1, _provider.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task GetSentiment_AcceptsScoreBoundaries(int score)
    {
        _provider.Body = Reading.Replace("\"72\"", $"\"{score}\"");
        var data = await GetDataAsync();
        Assert.Equal(score, data.GetProperty("score").GetInt32());
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(504)]
    public async Task GetSentiment_HttpFailureAllowsRecovery(int status)
    {
        _provider.Status = (HttpStatusCode)status;
        AssertUnavailable(await GetDataAsync());
        _provider.Status = HttpStatusCode.OK;
        Assert.True((await GetDataAsync()).GetProperty("isAvailable").GetBoolean());
    }

    [Theory]
    [InlineData("120")]
    [InlineData(null)]
    public async Task GetSentiment_RateLimitPausesRequests(string? retryAfter)
    {
        _provider.RetryAfter = retryAfter;
        _provider.Status = HttpStatusCode.TooManyRequests;
        AssertUnavailable(await GetDataAsync());
        AssertUnavailable(await GetDataAsync());
        Assert.Equal(1, _provider.Calls);
    }

    [Fact]
    public async Task GetSentiment_ZeroRetryAfterAllowsImmediateRecovery()
    {
        _provider.RetryAfter = "0";
        _provider.Status = HttpStatusCode.TooManyRequests;
        AssertUnavailable(await GetDataAsync());

        _provider.Status = HttpStatusCode.OK;
        Assert.True((await GetDataAsync()).GetProperty("isAvailable").GetBoolean());
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"data":[]}""")]
    [InlineData("""{"data":[null]}""")]
    public async Task GetSentiment_MissingOrMalformedResponseIsUnavailable(string body)
    {
        _provider.Body = body;
        AssertUnavailable(await GetDataAsync());
    }

    [Theory]
    [InlineData("\"72\"", "-1")]
    [InlineData("\"72\"", "101")]
    [InlineData("\"72\"", "null")]
    [InlineData("Greed", " ")]
    [InlineData("1704067200", "yesterday")]
    [InlineData("1704067200", "253402300800")]
    [InlineData("1704067200", "0")]
    [InlineData("null", "\"provider error\"")]
    public async Task GetSentiment_InvalidFieldsOrProviderErrorAreUnavailable(string field, string replacement)
    {
        _provider.Body = Reading.Replace(field, replacement);
        AssertUnavailable(await GetDataAsync());
    }

    [Fact]
    public async Task GetSentiment_MissingScoreIsUnavailableAndNotCached()
    {
        _provider.Body = """{"data":[{"timestamp":"1704067200","value_classification":"Fear"}]}""";
        AssertUnavailable(await GetDataAsync());

        _provider.Body = Reading;
        Assert.Equal(72, (await GetDataAsync()).GetProperty("score").GetInt32());
        Assert.Equal(2, _provider.Calls);
    }

    [Fact]
    public async Task GetSentiment_NetworkFailureIsUnavailable()
    {
        _provider.Failure = new HttpRequestException();
        AssertUnavailable(await GetDataAsync());
    }

    [Fact]
    public async Task GetSentiment_TimeoutIsUnavailable()
    {
        _provider.Delay = true;
        AssertUnavailable(await GetDataAsync());
    }

    [Fact]
    public async Task GetLatest_CallerCancellationPropagates()
    {
        _provider.Delay = true;
        var client = _factory.Services.GetRequiredService<AlternativeMeClient>();
        using var cancellation = new CancellationTokenSource();
        var pending = client.GetLatestAsync(cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task SentimentExpiresAfterOneHourIndependentlyOfQuotes()
    {
        using var first = await _client.GetAsync(Url);
        Assert.Equal("MISS", first.Headers.GetValues("X-Cache").Single());
        Assert.Equal("3600", first.Headers.GetValues("X-Cache-Expires-In").Single());
        await _client.GetStringAsync("/api/market/coins/1");
        _clock.Advance(300);
        using var hit = await _client.GetAsync(Url);
        Assert.Equal("HIT", hit.Headers.GetValues("X-Cache").Single());
        Assert.Equal("3300", hit.Headers.GetValues("X-Cache-Expires-In").Single());
        await _client.GetStringAsync("/api/market/coins/1");
        Assert.Equal(1, _provider.Calls);
        Assert.Equal(2, _coins.Calls);

        _clock.Advance(3300);
        using var expired = await _client.GetAsync(Url);
        Assert.Equal("MISS", expired.Headers.GetValues("X-Cache").Single());
        Assert.Equal("3600", expired.Headers.GetValues("X-Cache-Expires-In").Single());
        Assert.Equal(2, _provider.Calls);
    }

    [Fact]
    public async Task SentimentStillLoadsDuringCoinMarketCapCooldown()
    {
        _coins.Status = HttpStatusCode.TooManyRequests;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync("/api/market/coins")).StatusCode);

        var data = await GetDataAsync();
        Assert.Equal(72, data.GetProperty("score").GetInt32());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync("/api/market/coins/1")).StatusCode);
        Assert.Equal(1, _coins.Calls);
        var attempt = Assert.Single(_log.Attempts);
        Assert.Equal("Sentiment", attempt.Fields["Operation"]);
        Assert.Equal("Success", attempt.Fields["Outcome"]);
    }

    private async Task<JsonElement> GetDataAsync()
    {
        using var response = await _client.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        if (!data.GetProperty("isAvailable").GetBoolean())
        {
            Assert.False(response.Headers.Contains("X-Cache"));
            Assert.False(response.Headers.Contains("X-Cache-Expires-In"));
        }
        return data.Clone();
    }

    private static void AssertUnavailable(JsonElement data)
    {
        Assert.False(data.GetProperty("isAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("score").ValueKind);
        Assert.Equal(JsonValueKind.Null, data.GetProperty("classification").ValueKind);
        Assert.Equal(JsonValueKind.Null, data.GetProperty("timestamp").ValueKind);
    }

    private class ProviderHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? LastUrl { get; private set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Body { get; set; } = Reading;
        public string? RetryAfter { get; set; }
        public bool Delay { get; set; }
        public HttpRequestException? Failure { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            LastUrl = request.RequestUri?.AbsoluteUri;
            if (Failure is not null)
            {
                throw Failure;
            }

            if (Delay)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), token);
            }

            var response = new HttpResponseMessage(Status) { Content = new StringContent(Body) };
            if (RetryAfter is not null)
            {
                response.Headers.Add("Retry-After", RetryAfter);
            }
            return response;
        }
    }
}
