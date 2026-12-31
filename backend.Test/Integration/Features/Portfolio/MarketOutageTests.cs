using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Features.Portfolio.Contracts;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Test.TestDoubles;
using backend.Test.TestDoubles.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace backend.Test.Integration.Features.Portfolio;

public class MarketOutageTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private const string History = "/api/portfolio/transactions";

    [Fact]
    public async Task LessonsLoginAndRecordedTradesRemainAvailableUntilValuationsRecover()
    {
        var clock = new TestClock();
        var provider = new FakeCoinMarketCapHandler();
        await using var factory = await database.CreateFactoryAsync(services =>
        {
            services.AddSingleton<TimeProvider>(clock);
            services.Configure<MemoryCacheOptions>(options => options.Clock = clock);
            services.Configure<CoinMarketCapOptions>(options => options.InitialBackoff = TimeSpan.FromMilliseconds(10));
            services.AddHttpClient<CoinMarketCapClient>().ConfigurePrimaryHttpMessageHandler(() => provider);
        });

        using var owner = ApiWebApplicationFactory.CreateApiClient(factory);
        var account = new { email = "owner@example.test", password = $"A!8z{Guid.NewGuid():N}" };
        await SetToken(owner);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/auth/register", account)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync("/api/auth/login", account)).StatusCode);
        await SetToken(owner);
        using var buy = await owner.PostAsJsonAsync(History, new { cmcCoinId = 1, side = "BUY", quantity = 2 });
        Assert.Equal(HttpStatusCode.Created, buy.StatusCode);
        var purchase = await ReadPurchase(owner);
        Assert.Equal("BUY", purchase.Side);
        Assert.Equal(1, purchase.CmcCoinId);
        Assert.Equal(2m, purchase.Quantity);
        Assert.Equal(2m, purchase.UnitPriceUsd);
        await CheckPosition(owner, clock.UtcNow);

        clock.Advance(300);
        provider.Status = HttpStatusCode.ServiceUnavailable;
        for (var operation = 0; operation < 3; operation++)
        {
            using var failed = await owner.GetAsync("/api/market/coins/1");
            Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
        }
        var callsAtBreak = provider.Calls;
        using var blocked = await owner.GetAsync("/api/market/coins/2");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, blocked.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(30), blocked.Headers.RetryAfter?.Delta);
        Assert.Equal(callsAtBreak, provider.Calls);

        using var visitor = ApiWebApplicationFactory.CreateApiClient(factory);
        var lessons = await Data(visitor, "/api/learning/lessons");
        Assert.NotEmpty(lessons.EnumerateArray());
        var slug = lessons[0].GetProperty("slug").GetString();
        var lesson = await Data(visitor, $"/api/learning/lessons/{slug}");
        Assert.Equal(slug, lesson.GetProperty("slug").GetString());
        Assert.False(string.IsNullOrWhiteSpace(lesson.GetProperty("content").GetString()));

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(History)).StatusCode);
        await SetToken(visitor);
        Assert.Equal(HttpStatusCode.NoContent, (await visitor.PostAsJsonAsync("/api/auth/login", account)).StatusCode);
        var profile = await Data(visitor, "/api/me");
        Assert.Equal(account.email, profile.GetProperty("email").GetString());
        Assert.Equal(purchase, await ReadPurchase(visitor));
        await CheckPosition(visitor, null);
        Assert.Equal(callsAtBreak, provider.Calls);

        clock.Advance(30);
        provider.Status = HttpStatusCode.OK;
        provider.LastUpdated = clock.UtcNow.ToString("O");
        await CheckPosition(visitor, clock.UtcNow);
        Assert.Equal(purchase, await ReadPurchase(visitor));
        Assert.Equal(callsAtBreak + 1, provider.Calls);
    }

    private static async Task<JsonElement> Data(HttpClient client, string path)
    {
        var response = await client.GetFromJsonAsync<JsonElement>(path);
        return response.GetProperty("data");
    }

    private static async Task SetToken(HttpClient client)
    {
        var token = await Data(client, "/api/auth/antiforgery");
        var header = token.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, token.GetProperty("requestToken").GetString());
    }

    private static async Task<TransactionDto> ReadPurchase(HttpClient client)
    {
        var history = await Data(client, History);
        var item = Assert.Single(history.GetProperty("items").EnumerateArray());
        return item.Deserialize<TransactionDto>(JsonSerializerOptions.Web)!;
    }

    private static async Task CheckPosition(HttpClient client, DateTimeOffset? quoteTime)
    {
        var summary = await Data(client, "/api/portfolio");
        var holding = Assert.Single(summary.GetProperty("holdings").EnumerateArray());
        Assert.Equal(1, holding.GetProperty("cmcCoinId").GetInt32());
        Assert.Equal(2m, holding.GetProperty("quantity").GetDecimal());
        Assert.Equal(2m, holding.GetProperty("averageBuyPriceUsd").GetDecimal());
        Assert.Equal(quoteTime.HasValue, summary.GetProperty("isValuationComplete").GetBoolean());
        Assert.Equal(quoteTime, holding.GetProperty("quoteTimestampUtc").Deserialize<DateTimeOffset?>());
        Assert.Equal(quoteTime.HasValue ? 2m : null, holding.GetProperty("currentPriceUsd").Deserialize<decimal?>());
        Assert.Equal(quoteTime.HasValue ? 4m : null, holding.GetProperty("currentValueUsd").Deserialize<decimal?>());
        Assert.Equal(quoteTime.HasValue ? 4m : null, summary.GetProperty("totalValueUsd").Deserialize<decimal?>());
    }
}
