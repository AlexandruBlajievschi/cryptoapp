using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Features.Portfolio.Contracts;
using backend.Features.Portfolio.Entities;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Portfolio;

public class TradeEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private const string Url = "/api/portfolio/transactions";
    private ApiWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private readonly Quotes _quotes = new();

    public async Task InitializeAsync()
    {
        _factory = await database.CreateFactoryAsync(services =>
            services.AddHttpClient<CoinMarketCapClient>().ConfigurePrimaryHttpMessageHandler(() => _quotes));
        _client = ApiWebApplicationFactory.CreateApiClient(_factory);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_factory != null) await _factory.DisposeAsync();
    }

    private static async Task Token(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        var data = response.GetProperty("data");
        var header = data.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, data.GetProperty("requestToken").GetString());
    }

    private static async Task Login(HttpClient client)
    {
        await Token(client);
        var account = new { email = $"{Guid.NewGuid():N}@example.test", password = $"A!8z{Guid.NewGuid():N}" };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", account)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", account)).StatusCode);
        await Token(client);
    }

    private static Task<HttpResponseMessage> Trade(HttpClient client, string side, decimal quantity, int cmcCoinId = 1) =>
        client.PostAsJsonAsync(Url, new { cmcCoinId, side, quantity });

    private async Task<List<VirtualPortfolio>> Portfolios()
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().VirtualPortfolios
            .Include(p => p.Transactions).AsNoTracking().ToListAsync();
    }

    [Fact]
    public async Task BuysAccumulateAndPartialAndFullSalesPreserveHistory()
    {
        await Login(_client);
        var buy = await Trade(_client, "BUY", 0.125m);
        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);
        var json = await buy.Content.ReadFromJsonAsync<JsonElement>();
        var dto = json.GetProperty("data").Deserialize<TransactionDto>(JsonSerializerOptions.Web)!;
        Assert.Equal(1, dto.CmcCoinId);
        Assert.Equal("BUY", dto.Side);
        Assert.Equal(2.5m, dto.UnitPriceUsd);
        Assert.Equal(0.3125m, json.GetProperty("data").GetProperty("totalUsd").GetDecimal());
        Assert.Equal(DateTimeKind.Utc, dto.OccurredAtUtc.Kind);
        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "BUY", 0.075m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Trade(_client, "SELL", 0.01m, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "SELL", 0.05m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Trade(_client, "SELL", 0.1500000000000001m)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "SELL", 0.15m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Trade(_client, "SELL", 0.01m)).StatusCode);
        var trades = Assert.Single(await Portfolios()).Transactions;
        Assert.Equal(4, trades.Count);
        Assert.Equal(0.125m, trades.Single(t => t.Id == dto.Id).Quantity);
        Assert.Equal(2, trades.Count(t => t.Side == TransactionSide.SELL));
    }

    [Fact]
    public async Task UsersCannotSellAnotherAccountsCoinsOrSupplyOwnershipOrPrice()
    {
        await Login(_client);
        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "BUY", 1)).StatusCode);
        var owner = Assert.Single(await Portfolios());
        using var other = ApiWebApplicationFactory.CreateApiClient(_factory);
        await Login(other);
        Assert.Equal(HttpStatusCode.Conflict, (await Trade(other, "SELL", 1)).StatusCode);
        foreach (var extra in new Dictionary<string, object>
                 { ["portfolioId"] = owner.Id, ["userId"] = owner.UserId, ["unitPriceUsd"] = 1, ["occurredAtUtc"] = DateTime.UtcNow })
        {
            var body = new Dictionary<string, object>
                { ["cmcCoinId"] = 1, ["side"] = "BUY", ["quantity"] = 1, [extra.Key] = extra.Value };
            Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync(Url, body)).StatusCode);
        }
        Assert.Single(Assert.Single(await Portfolios()).Transactions);
        Assert.Equal(HttpStatusCode.Created, (await Trade(other, "BUY", 0.25m)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Trade(other, "SELL", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "SELL", 1)).StatusCode);
        Assert.Equal(2, (await Portfolios()).Count);
    }

    [Fact]
    public async Task AuthAntiforgeryAndValidationRunBeforeQuoteLookup()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trade(_client, "BUY", 1)).StatusCode);
        await Login(_client);
        foreach (var quantity in new[] { 0m, -1m, 0.00000000000000001m, 1000000000000m })
            Assert.Equal(HttpStatusCode.BadRequest, (await Trade(_client, "BUY", quantity)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Trade(_client, "HOLD", 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Trade(_client, "BUY", 1, 0)).StatusCode);
        _client.DefaultRequestHeaders.Clear();
        Assert.Equal(HttpStatusCode.BadRequest, (await Trade(_client, "BUY", 1)).StatusCode);
        Assert.Equal(0, _quotes.Calls);
        Assert.Empty(await Portfolios());
    }

    [Fact]
    public async Task MissingCoinAndUnusablePricesNeverCreatePortfolio()
    {
        await Login(_client);
        Assert.Equal(HttpStatusCode.NotFound, (await Trade(_client, "BUY", 1, 999)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Trade(_client, "BUY", 1, 3)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Trade(_client, "BUY", 1, 4)).StatusCode);
        Assert.Empty(await Portfolios());
    }

    [Fact]
    public async Task ConcurrentFirstBuysSharePortfolioAndOnlyOneConflictingSellCommits()
    {
        await Login(_client);
        var buys = await Task.WhenAll(Trade(_client, "BUY", 0.5m), Trade(_client, "BUY", 0.5m));
        Assert.All(buys, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var sales = await Task.WhenAll(Trade(_client, "SELL", 0.8m), Trade(_client, "SELL", 0.8m));
        Assert.Single(sales, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(sales, r => r.StatusCode == HttpStatusCode.Conflict);
        var trades = Assert.Single(await Portfolios()).Transactions;
        Assert.Equal(3, trades.Count);
        Assert.Equal(0.2m, trades.Sum(t => t.Side == TransactionSide.BUY ? t.Quantity : -t.Quantity));
    }

    private static async Task<JsonElement> ReadPortfolio(HttpClient client)
    {
        var json = await client.GetFromJsonAsync<JsonElement>("/api/portfolio");
        return json.GetProperty("data");
    }

    [Fact]
    public async Task PortfolioRequiresLoginAndOnlyReturnsCurrentOwnersOpenPositions()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/portfolio")).StatusCode);
        await Login(_client);
        var empty = await ReadPortfolio(_client);
        Assert.Empty(empty.GetProperty("holdings").EnumerateArray());
        Assert.Equal(0m, empty.GetProperty("totalValueUsd").GetDecimal());
        Assert.Empty(await Portfolios());
        Assert.Equal(0, _quotes.Calls);

        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "BUY", 0.5m, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Trade(_client, "BUY", 1)).StatusCode);
        var view = await ReadPortfolio(_client);
        Assert.Equal("USD", view.GetProperty("quoteCurrency").GetString());
        Assert.True(view.GetProperty("isValuationComplete").GetBoolean());
        Assert.Equal(3.75m, view.GetProperty("totalValueUsd").GetDecimal());
        var holdings = view.GetProperty("holdings");
        Assert.Equal(2, holdings.GetArrayLength());
        Assert.Equal(1, holdings[0].GetProperty("cmcCoinId").GetInt32());
        Assert.Equal(2, holdings[1].GetProperty("cmcCoinId").GetInt32());
        Assert.Equal(0.5m, holdings[1].GetProperty("quantity").GetDecimal());
        Assert.Equal(2, _quotes.Calls);

        using var other = ApiWebApplicationFactory.CreateApiClient(_factory);
        await Login(other);
        Assert.Empty((await ReadPortfolio(other)).GetProperty("holdings").EnumerateArray());
    }

    [Fact]
    public async Task PartialOutagePreservesPositionsAndSkipsClosedCoins()
    {
        await Login(_client);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var portfolio = new VirtualPortfolio { UserId = await db.Users.Select(u => u.Id).SingleAsync() };
        foreach (var id in new[] { 1, 2, 3, 4, 999 })
        {
            portfolio.Transactions.Add(Recorded(id, TransactionSide.BUY));
            if (id == 2) portfolio.Transactions.Add(Recorded(id, TransactionSide.SELL));
        }
        db.VirtualPortfolios.Add(portfolio);
        await db.SaveChangesAsync();

        var data = await ReadPortfolio(_client);
        Assert.False(data.GetProperty("isValuationComplete").GetBoolean());
        Assert.Equal(JsonValueKind.Null, data.GetProperty("totalValueUsd").ValueKind);
        var holdings = data.GetProperty("holdings").EnumerateArray().ToArray();
        Assert.Equal(new[] { 1, 3, 4, 999 }, holdings.Select(h => h.GetProperty("cmcCoinId").GetInt32()));
        Assert.Equal(4, _quotes.Calls);
        var first = holdings[0];
        Assert.Equal("T", first.GetProperty("symbol").GetString());
        Assert.Equal(25m, first.GetProperty("unrealizedPnlPercent").GetDecimal());
        Assert.Equal(5m, first.GetProperty("currentValueUsd").GetDecimal());
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero),
            first.GetProperty("quoteTimestampUtc").GetDateTimeOffset());
        Assert.All(holdings.Skip(1), h =>
        {
            Assert.False(h.GetProperty("isQuoteAvailable").GetBoolean());
            Assert.Equal(2m, h.GetProperty("quantity").GetDecimal());
            Assert.Equal(2m, h.GetProperty("averageBuyPriceUsd").GetDecimal());
            foreach (var field in new[] { "currentPriceUsd", "currentValueUsd", "unrealizedPnlPercent", "quoteTimestampUtc" })
                Assert.Equal(JsonValueKind.Null, h.GetProperty(field).ValueKind);
        });

        static VirtualTransaction Recorded(int id, TransactionSide side) => new()
        {
            CmcCoinId = id, Side = side, Quantity = 2m, UnitPriceUsd = 2m,
            OccurredAtUtc = DateTime.UnixEpoch.AddMinutes((int)side)
        };
    }

    private sealed class Quotes : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            var id = int.Parse(QueryHelpers.ParseQuery(request.RequestUri!.Query)["id"].ToString());
            var price = id == 3 ? 0m : 2.5m;
            var body = id == 999 ? """{"data":[]}""" : FormattableString.Invariant($$$"""
                {"data":[{"id":{{{id}}},"name":"Test","symbol":"T","cmc_rank":1,
                "quote":[{"symbol":"USD","price":{{{price}}},"market_cap":50,"volume_24h":1,
                "percent_change_24h":0,"last_updated":"2026-12-22T12:00:00Z"}]}]}
                """);
            var status = id == 4 ? HttpStatusCode.BadGateway : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
