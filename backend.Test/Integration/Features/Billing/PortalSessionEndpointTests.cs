using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Features.Billing.Entities;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Stripe;
using Stripe.BillingPortal;
using static backend.Test.Integration.Features.Billing.CheckoutEndpointTests;

namespace backend.Test.Integration.Features.Billing;

public class PortalSessionEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private const string Url = "/api/billing/portal-session";
    private readonly PortalSessions _stripe = new();

    private Task<ApiWebApplicationFactory> Factory() =>
        database.CreateFactoryAsync(services => services.AddSingleton<SessionService>(_stripe));

    private static BillingSubscription Row(string user, string customer, string status) => new()
    {
        UserId = user, StripeCustomerId = customer, StripeSubscriptionId = $"sub_{Guid.NewGuid():N}",
        StripePriceId = "price_fake", Status = status, CurrentPeriodEndUtc = DateTimeOffset.UtcNow.AddDays(1),
        CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
    };

    private static async Task<bool> CanManage(HttpClient client)
    {
        var result = await client.GetFromJsonAsync<JsonElement>("/api/billing/entitlements");
        return result.GetProperty("data").GetProperty("canManageBilling").GetBoolean();
    }

    [Fact]
    public async Task RejectsGuestMissingTokenOverridesAndAbsentSubscription()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(Url, null)).StatusCode);
        await Login(client);
        Assert.False(await CanManage(client));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        await PremiumTestAccount.SetAsync(factory.Services);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Url, new { customer = "cus_other" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Url + "?returnUrl=other", null)).StatusCode);
        client.DefaultRequestHeaders.Clear();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync(Url, null)).StatusCode);
        Assert.Empty(_stripe.Customers);
    }

    [Fact]
    public async Task SelectsCurrentCustomerAndRejectsSharedOrAmbiguousHistory()
    {
        await using var factory = await Factory();
        using var alice = ApiWebApplicationFactory.CreateApiClient(factory);
        using var bob = ApiWebApplicationFactory.CreateApiClient(factory);
        var a = await Login(alice);
        var b = await Login(bob);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var old = Row(a, "cus_old", "canceled");
        var current = Row(a, "cus_a", "active");
        db.BillingSubscriptions.AddRange(old, Row(b, "cus_b", "past_due"));
        await db.SaveChangesAsync();
        Assert.False(await CanManage(alice));
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PostAsync(Url, null)).StatusCode);
        db.BillingSubscriptions.Add(current);
        await db.SaveChangesAsync();
        foreach (var client in new[] { alice, bob })
        {
            Assert.True(await CanManage(client));
            var response = await client.PostAsync(Url, null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("https://billing.stripe.com/p/session/test", body.GetProperty("data").GetProperty("portalUrl").GetString());
        }
        old.Status = "unpaid";
        await db.SaveChangesAsync();
        Assert.False(await CanManage(alice));
        Assert.Equal(HttpStatusCode.Conflict, (await alice.PostAsync(Url, null)).StatusCode);
        old.Status = "canceled";
        db.BillingSubscriptions.Add(Row(a, "cus_b", "canceled"));
        await db.SaveChangesAsync();
        Assert.False(await CanManage(bob));
        Assert.Equal(HttpStatusCode.Conflict, (await bob.PostAsync(Url, null)).StatusCode);
        Assert.Equal(new[] { "cus_a", "cus_b" }, _stripe.Customers);
    }

    [Fact]
    public async Task ExpiredAccessAndWrongPriceCannotOpenPortalButUnpaidCustomerCanRecover()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var owner = await Login(client);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var expired = Row(owner, "cus_a", "active");
        expired.CurrentPeriodEndUtc = DateTimeOffset.UtcNow.AddDays(-1);
        var other = Row(owner, "cus_other", "active");
        other.StripePriceId = "price_other";
        db.BillingSubscriptions.AddRange(expired, other);
        await db.SaveChangesAsync();
        Assert.False(await CanManage(client));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        expired.Status = "unpaid";
        await db.SaveChangesAsync();
        Assert.True(await CanManage(client));
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync(Url, null)).StatusCode);
        Assert.Equal("cus_a", Assert.Single(_stripe.Customers));
    }

    [Theory]
    [InlineData(429, 503)]
    [InlineData(401, 502)]
    public async Task ProviderFailureLeavesEntitlementsAvailable(int status, int expected)
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(client);
        await PremiumTestAccount.SetAsync(factory.Services);
        _stripe.Failure = (HttpStatusCode)status;
        var response = await client.PostAsync(Url, null);
        Assert.Equal(expected, (int)response.StatusCode);
        Assert.DoesNotContain("private", await response.Content.ReadAsStringAsync());
        Assert.True(await CanManage(client));
        Assert.Single(_stripe.Customers);
    }

    private sealed class PortalSessions : SessionService
    {
        public List<string> Customers { get; } = [];
        public HttpStatusCode? Failure;

        public override Task<Session> CreateAsync(SessionCreateOptions options, RequestOptions requestOptions,
            CancellationToken cancellationToken)
        {
            Customers.Add(options.Customer);
            Assert.Equal("http://localhost:5173/premium?portal=return", options.ReturnUrl);
            if (Failure.HasValue) throw new StripeException("private") { HttpStatusCode = Failure.Value };
            return Task.FromResult(new Session
            {
                Id = "bps_test", Customer = options.Customer, Url = "https://billing.stripe.com/p/session/test"
            });
        }
    }
}
