using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Test.TestDoubles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Stripe;
using Stripe.Checkout;

namespace backend.Test.Integration.Features.Billing;

public class CheckoutEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private const string Url = "/api/billing/checkout";
    private readonly StripeHandler _stripe = new();

    private Task<ApiWebApplicationFactory> Factory() => database.CreateFactoryAsync(services =>
        services.AddSingleton(_ => new SessionService(new StripeClient("sk_test_fake",
            httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0)))));

    private static async Task Token(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        var data = response.GetProperty("data");
        var header = data.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, data.GetProperty("requestToken").GetString());
    }

    private static async Task<string> Login(HttpClient client)
    {
        await Token(client);
        var account = new { email = $"{Guid.NewGuid():N}@example.test", password = $"A!8z{Guid.NewGuid():N}" };
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", account)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/login", account)).StatusCode);
        await Token(client);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        return me.GetProperty("data").GetProperty("id").GetString()!;
    }

    private static async Task<string> Checkout(HttpClient client)
    {
        var response = await client.PostAsync(Url, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("data").GetProperty("checkoutUrl").GetString()!;
    }

    [Fact]
    public async Task RejectsGuestMissingTokenAndSubmittedOverridesBeforeStripe()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(Url, null)).StatusCode);
        await Login(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Url,
            new { userId = "other", priceId = "price_other", amount = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Url + "?amount=1", null)).StatusCode);
        client.DefaultRequestHeaders.Clear();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Url, null)).StatusCode);
        Assert.Empty(_stripe.Keys);
    }

    [Fact]
    public async Task UsesConfiguredPriceAndLoggedInUserAndReusesOnlyTheirOpenSession()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var user = await Login(client);
        var urls = await Task.WhenAll(Checkout(client), Checkout(client));
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_1", urls[0]);
        Assert.Equal(urls[0], urls[1]);
        Assert.Single(_stripe.Keys);
        var form = QueryHelpers.ParseQuery(_stripe.Body);
        Assert.Equal("subscription", form["mode"].ToString());
        Assert.Equal("price_fake", form["line_items[0][price]"].ToString());
        Assert.Equal("1", form["line_items[0][quantity]"].ToString());
        Assert.Equal(user, form["client_reference_id"].ToString());
        Assert.Equal(user, form["subscription_data[metadata][userId]"].ToString());
        Assert.Equal("http://localhost:5173/premium?checkout=success", form["success_url"].ToString());
        Assert.Equal("http://localhost:5173/premium?checkout=cancel", form["cancel_url"].ToString());
        using var other = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(other);
        Assert.NotEqual(urls[0], await Checkout(other));
        Assert.Equal(2, _stripe.Keys.Distinct().Count());
    }

    [Fact]
    public async Task ReplacesExpiredButBlocksCompletedCheckout()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(client);
        var first = await Checkout(client);
        _stripe.Status = "expired";
        Assert.NotEqual(first, await Checkout(client));
        _stripe.Status = "complete";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        Assert.Equal(2, _stripe.Keys.Distinct().Count());
    }

    [Theory]
    [InlineData(429, 503)]
    [InlineData(503, 503)]
    [InlineData(401, 502)]
    [InlineData(200, 502)]
    public async Task HidesProviderErrorsAndRetriesWithSameKey(int status, int expected)
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(client);
        _stripe.Failure = status;
        var response = await client.PostAsync(Url, null);
        Assert.Equal(expected, (int)response.StatusCode);
        Assert.DoesNotContain("private", await response.Content.ReadAsStringAsync());
        _stripe.Failure = null;
        await Checkout(client);
        Assert.Equal(2, _stripe.Keys.Count);
        Assert.Single(_stripe.Keys.Distinct());
    }

    private sealed class StripeHandler : HttpMessageHandler
    {
        public List<string> Keys { get; } = [];
        public string Body = "";
        public string Status = "open";
        public int? Failure;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var create = request.Method == HttpMethod.Post;
            if (create)
            {
                Keys.Add(request.Headers.GetValues("Idempotency-Key").Single());
                Body = await request.Content!.ReadAsStringAsync(ct);
                await Task.Delay(20, ct);
            }
            if (Failure is int failure)
                return new((HttpStatusCode)failure)
                {
                    Content = JsonContent.Create(new { error = new { message = "private" } })
                };

            var id = create ? $"cs_test_{Keys.Count}" : request.RequestUri!.Segments.Last();
            var status = create ? "open" : Status;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    id, @object = "checkout.session", status, mode = "subscription",
                    client_reference_id = QueryHelpers.ParseQuery(Body)["client_reference_id"].ToString(),
                    url = status == "open" ? "https://checkout.stripe.com/c/pay/" + id : null
                })
            };
        }
    }
}
