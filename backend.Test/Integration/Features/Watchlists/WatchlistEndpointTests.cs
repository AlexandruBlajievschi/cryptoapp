using backend.Test.Integration.Features.Billing;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using backend.Features.Watchlists.Contracts;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Test.TestDoubles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Watchlists;

public class WatchlistEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private const string Lists = "/api/watchlists";
    private const string Email = "owner@example.test";
    private readonly string _password = $"Test!9{Guid.NewGuid():N}";
    private readonly CoinProvider _provider = new();
    private ApiWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = await database.CreateFactoryAsync(services =>
            services.AddHttpClient<CoinMarketCapClient>()
                .ConfigurePrimaryHttpMessageHandler(() => _provider));
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory is not null) await _factory.DisposeAsync();
    }

    private static async Task TokenAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        var data = response.GetProperty("data");
        var header = data.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, data.GetProperty("requestToken").GetString());
    }

    private async Task<int> LoginAsync(HttpClient client, string email = Email, bool register = true)
    {
        await TokenAsync(client);
        var body = new { email, password = _password };
        if (register)
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", body)).StatusCode);
        await TokenAsync(client);
        return (await ReadAsync(client)).Id;
    }

    private static async Task<WatchlistDto> ReadAsync(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>(Lists);
        return Assert.Single(response.GetProperty("data").Deserialize<WatchlistDto[]>(JsonSerializerOptions.Web)!);
    }

    private static Task<HttpResponseMessage> Add(HttpClient client, int list, int coin) =>
        client.PostAsJsonAsync($"{Lists}/{list}/coins", new { cmcCoinId = coin });

    private static Task<HttpResponseMessage> Remove(HttpClient client, int list, int coin) =>
        client.DeleteAsync($"{Lists}/{list}/coins/{coin}");

    private static async Task AssertConflict(HttpResponseMessage response, string title)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(title, problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task PremiumLimitsAreAtomicAndDowngradePreservesLists()
    {
        var id = await LoginAsync(_client);
        Task<HttpResponseMessage> Create(string name) => _client.PostAsJsonAsync(Lists, new { name });
        Assert.Equal(HttpStatusCode.Forbidden, (await Create("Extra")).StatusCode);
        await PremiumTestAccount.SetAsync(_factory.Services);
        Assert.Equal(50, (await ReadAsync(_client)).CoinLimit);
        Assert.Equal(HttpStatusCode.BadRequest, (await Create(" ")).StatusCode);
        for (var i = 1; i <= 3; i++)
            Assert.Equal(HttpStatusCode.Created, (await Create($"Extra {i}")).StatusCode);
        var results = await Task.WhenAll(Create("Fourth"), Create("Fifth"));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var created = Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        var extra = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetInt32();
        for (var i = 1; i <= 49; i++)
            Assert.Equal(HttpStatusCode.Created, (await Add(_client, extra, i)).StatusCode);
        _provider.WaitForBoth = true;
        var coins = await Task.WhenAll(Add(_client, extra, 50), Add(_client, extra, 51));
        Assert.Single(coins, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(coins, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.Created, (await Add(_client, id, 1)).StatusCode);
        await PremiumTestAccount.SetAsync(_factory.Services, false);
        Assert.Equal(10, (await ReadAsync(_client)).CoinLimit);
        Assert.Equal(HttpStatusCode.NotFound, (await Remove(_client, extra, 1)).StatusCode);
        await PremiumTestAccount.SetAsync(_factory.Services);
        var lists = (await _client.GetFromJsonAsync<JsonElement>(Lists)).GetProperty("data");
        Assert.Equal(5, lists.GetArrayLength());
        Assert.Equal(50, lists[4].GetProperty("coinIds").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await Remove(_client, extra, 1)).StatusCode);
    }

    [Fact]
    public async Task AddAndRemove_PersistAcrossLoginAndReuseFreedSlot()
    {
        var id = await LoginAsync(_client);
        var list = await ReadAsync(_client);
        Assert.True(list.IsDefault);
        Assert.Equal("My Watchlist", list.Name);
        Assert.Equal(10, list.CoinLimit);
        Assert.Empty(list.CoinIds);
        for (var coin = 1; coin <= 10; coin++)
        {
            var added = await Add(_client, id, coin);
            Assert.Equal(HttpStatusCode.Created, added.StatusCode);
            Assert.Equal($"{Lists}/{id}/coins/{coin}", added.Headers.Location?.ToString());
        }
        await AssertConflict(await Add(_client, id, 1), "Coin already saved.");
        await AssertConflict(await Add(_client, id, 11), "Watchlist limit reached.");
        Assert.Equal(10, _provider.Calls);
        Assert.Equal(HttpStatusCode.NoContent, (await Remove(_client, id, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Remove(_client, id, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Add(_client, id, 11)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(id, await LoginAsync(_client, register: false));
        Assert.Equal(Enumerable.Range(2, 10), (await ReadAsync(_client)).CoinIds);
        Assert.Equal(11, _provider.Calls);
    }

    [Fact]
    public async Task AnotherAccountCannotReadAddOrDeleteUsingOwnersId()
    {
        var id = await LoginAsync(_client);
        Assert.Equal(HttpStatusCode.Created, (await Add(_client, id, 1)).StatusCode);
        using var other = ApiWebApplicationFactory.CreateApiClient(_factory);
        Assert.NotEqual(id, await LoginAsync(other, "other@example.test"));
        Assert.Empty((await ReadAsync(other)).CoinIds);
        Assert.Equal(HttpStatusCode.NotFound, (await Add(other, id, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Remove(other, id, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Add(other, int.MaxValue, 2)).StatusCode);
        Assert.Equal(1, Assert.Single((await ReadAsync(_client)).CoinIds));
        Assert.Equal(1, _provider.Calls);
    }

    [Fact]
    public async Task GuestsAndWritesWithoutAntiforgeryAreRejected()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(Lists)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Add(_client, 1, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Remove(_client, 1, 1)).StatusCode);
        var id = await LoginAsync(_client);
        _client.DefaultRequestHeaders.Clear();
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(_client, id, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Remove(_client, id, 1)).StatusCode);
        Assert.Equal(0, _provider.Calls);
    }

    [Fact]
    public async Task InvalidInputsNeverReachProviderAndUnknownCoinsAreNotStored()
    {
        var id = await LoginAsync(_client);
        foreach (var json in new[] { "{}", "{", """{"cmcCoinId":0}""", """{"cmcCoinId":-1}""",
                     """{"cmcCoinId":1,"userId":"someone"}""" })
        {
            var response = await _client.PostAsync($"{Lists}/{id}/coins",
                new StringContent(json, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Add(_client, 0, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Remove(_client, id, -1)).StatusCode);
        Assert.Equal(0, _provider.Calls);
        Assert.Equal(HttpStatusCode.NotFound, (await Add(_client, id, 999)).StatusCode);
        Assert.Equal(1, _provider.Calls);
        Assert.Empty((await ReadAsync(_client)).CoinIds);
    }

    [Fact]
    public async Task StaleDisplayPriceCannotValidateWatchlistAddition()
    {
        var id = await LoginAsync(_client);
        await MarketTestData.ExpireQuoteAsync(_factory.Services, 1);
        _provider.Status = HttpStatusCode.TooManyRequests;
        using var display = await _client.GetAsync("/api/market/coins/1?allowStale=true");
        Assert.Equal("STALE", display.Headers.GetValues("X-Cache").Single());
        using var added = await _client.PostAsJsonAsync($"{Lists}/{id}/coins?allowStale=true", new { cmcCoinId = 1 });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, added.StatusCode);
        Assert.Empty((await ReadAsync(_client)).CoinIds);
    }

    [Fact]
    public async Task ProviderErrorsDoNotSaveCoinsOrPreventRemoval()
    {
        var id = await LoginAsync(_client);
        Assert.Equal(HttpStatusCode.Created, (await Add(_client, id, 1)).StatusCode);
        _provider.InvalidData = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Add(_client, id, 2)).StatusCode);
        _provider.InvalidData = false;
        _provider.Status = HttpStatusCode.BadGateway;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Add(_client, id, 2)).StatusCode);
        _provider.Timeout = true;
        Assert.Equal(HttpStatusCode.GatewayTimeout, (await Add(_client, id, 2)).StatusCode);
        _provider.Timeout = false;
        _provider.Status = HttpStatusCode.TooManyRequests;
        var limited = await Add(_client, id, 2);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, limited.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(30), limited.Headers.RetryAfter?.Delta);
        var calls = _provider.Calls;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Add(_client, id, 2)).StatusCode);
        Assert.Equal(calls, _provider.Calls);
        Assert.Equal(1, Assert.Single((await ReadAsync(_client)).CoinIds));
        Assert.Equal(HttpStatusCode.NoContent, (await Remove(_client, id, 1)).StatusCode);
        Assert.Empty((await ReadAsync(_client)).CoinIds);
    }

    [Theory]
    [InlineData(10, "Coin already saved.")]
    [InlineData(11, "Watchlist limit reached.")]
    public async Task TwoRequestsForLastSlot_OnlyOneCommits(int otherCoin, string title)
    {
        var id = await LoginAsync(_client);
        for (var coin = 1; coin <= 9; coin++)
            Assert.Equal(HttpStatusCode.Created, (await Add(_client, id, coin)).StatusCode);

        // Identical coin requests share one outbound call.
        _provider.WaitForBoth = otherCoin != 10;
        var responses = await Task.WhenAll(Add(_client, id, 10), Add(_client, id, otherCoin));
        Assert.Equal(otherCoin == 10 ? 10 : 11, _provider.Calls);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        await AssertConflict(Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict), title);
        var coins = (await ReadAsync(_client)).CoinIds;
        Assert.Equal(10, coins.Length);
        Assert.Equal(10, coins.Distinct().Count());
        Assert.Contains(coins.Last(), new[] { 10, otherCoin });
    }

    private sealed class CoinProvider : HttpMessageHandler
    {
        private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waiting;
        public int Calls;
        public bool WaitForBoth { get; set; }
        public bool Timeout { get; set; }
        public bool InvalidData { get; set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (WaitForBoth)
            {
                // Both requests must pass the initial capacity check before either can write.
                if (Interlocked.Increment(ref _waiting) == 2) _both.TrySetResult();
                await _both.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            }
            if (Timeout) throw new TaskCanceledException("Simulated provider timeout");
            var id = int.Parse(QueryHelpers.ParseQuery(request.RequestUri!.Query)["id"].ToString());
            var body = id == 999 ? """{"data":[]}""" : $$$"""
                {"data":[{"id":{{{id}}},"name":"Test","symbol":"T","cmc_rank":1,
                "quote":[{"symbol":"USD","price":2,"market_cap":50,"volume_24h":1,
                "percent_change_24h":0,"last_updated":"2026-12-20T12:00:00Z"}]}]}
                """;
            if (InvalidData) body = """{"data":null}""";
            var response = new HttpResponseMessage(Status) { Content = new StringContent(body) };
            if (Status == HttpStatusCode.TooManyRequests) response.Headers.Add("Retry-After", "30");
            return response;
        }
    }
}
