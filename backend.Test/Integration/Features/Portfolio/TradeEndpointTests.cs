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
