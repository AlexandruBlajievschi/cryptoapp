using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Features.Billing.Entities;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Stripe;
using Stripe.Checkout;

namespace backend.Test.Integration.Features.Billing;

public class CheckoutEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private const string Url = "/api/billing/checkout";
    private readonly StripeHandler _stripe = new();

    private Task<ApiWebApplicationFactory> Factory() => database.CreateFactoryAsync(services =>
    {
        var client = new StripeClient("sk_test_fake",
            httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0));
        services.AddSingleton(new SessionService(client));
        services.AddSingleton(new SubscriptionService(client));
        services.AddSingleton<TimeProvider>(new FixedClock());
    });

    private static async Task Token(HttpClient client)
    {
        var response = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery");
        var data = response.GetProperty("data");
        var header = data.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, data.GetProperty("requestToken").GetString());
    }

    internal static async Task<string> Login(HttpClient client, string? email = null, bool register = true)
    {
        await Token(client);
        var account = new { email = email ?? $"{Guid.NewGuid():N}@example.test", password = "LocalTest!123456" };
        if (register)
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

    private const string Entitlements = "/api/billing/entitlements";
    private const string PremiumCheck = "/api/billing/premium-check";

    private static async Task AssertAccess(HttpClient client, bool premium, bool cancel = false,
        string query = "")
    {
        using var response = await client.GetAsync(Entitlements + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var data = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal(5, data.EnumerateObject().Count());
        Assert.Equal(premium, data.GetProperty("isPremium").GetBoolean());
        Assert.Equal(premium ? "Premium" : "Free", data.GetProperty("plan").GetString());
        Assert.Equal(cancel, data.GetProperty("cancelAtPeriodEnd").GetBoolean());
        var end = data.GetProperty("currentPeriodEndUtc");
        if (premium) Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1900000000), end.GetDateTimeOffset());
        else Assert.Equal(JsonValueKind.Null, end.ValueKind);
        using var check = await client.GetAsync(PremiumCheck + query);
        Assert.Equal(premium ? HttpStatusCode.OK : HttpStatusCode.Forbidden, check.StatusCode);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(1850000000);
    }

    [Fact]
    public async Task PremiumRequiresOwnActiveUnexpiredSubscriptionForConfiguredPrice()
    {
        var clock = new FixedClock();
        await using var factory = await database.CreateFactoryAsync(s => s.AddSingleton<TimeProvider>(clock));
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Entitlements)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(PremiumCheck)).StatusCode);
        var owner = await Login(client);
        await AssertAccess(client, false);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = Subscription(owner, "sub_a", "active");
        row.CurrentPeriodEndUtc = DateTimeOffset.FromUnixTimeSeconds(1900000000);
        db.BillingSubscriptions.Add(row);
        await db.SaveChangesAsync();
        await AssertAccess(client, true);
        using var other = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(other);
        await AssertAccess(other, false, query: $"?userId={owner}&isPremium=true&status=active");

        row.StripePriceId = "price_other";
        await db.SaveChangesAsync();
        await AssertAccess(client, false);
        row.StripePriceId = "price_fake";
        foreach (var status in new[] { "trialing", "past_due", "unpaid", "canceled", "incomplete",
                     "incomplete_expired", "paused", "unknown" })
        {
            row.Status = status;
            await db.SaveChangesAsync();
            await AssertAccess(client, false);
        }
        row.Status = "active";
        row.CancelAtPeriodEnd = true;
        foreach (var end in new DateTimeOffset?[] { clock.GetUtcNow(), clock.GetUtcNow().AddSeconds(-1), null })
        {
            row.CurrentPeriodEndUtc = end;
            await db.SaveChangesAsync();
            await AssertAccess(client, false);
        }
    }

    [Fact]
    public async Task CancellationWebhookAllowsImmediateRepurchaseAndPreservesHistory()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var user = await Login(client);
        var first = await Checkout(client);
        await AssertAccess(client, false);
        _stripe.Status = "complete";
        await DeliverSubscription(client, "created");
        await AssertAccess(client, true);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        _stripe.SubscriptionStatus = "past_due";
        await DeliverSubscription(client, "updated");
        await AssertAccess(client, false);
        _stripe.SubscriptionStatus = "active";
        _stripe.CancelAtPeriodEnd = true;
        await DeliverSubscription(client, "updated");
        await AssertAccess(client, true, cancel: true);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        _stripe.CancelAtPeriodEnd = false;
        _stripe.CancelAt = 1900000000;
        await DeliverSubscription(client, "updated");
        await AssertAccess(client, true, cancel: true);
        _stripe.CancelAt = null;
        await DeliverSubscription(client, "updated");
        await AssertAccess(client, true);
        _stripe.SubscriptionStatus = "canceled";
        await DeliverSubscription(client, "deleted");
        await AssertAccess(client, false);

        Assert.NotEqual(first, await Checkout(client));
        Assert.Equal(2, _stripe.Keys.Distinct().Count());
        _stripe.SubscriptionId = "sub_new";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        _stripe.SubscriptionStatus = "active";
        await DeliverSubscription(client, "created");
        await AssertAccess(client, true);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.BillingSubscriptions.Where(s => s.UserId == user).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, s => s.StripeSubscriptionId == "sub_original" && s.Status == "canceled");
        Assert.Contains(rows, s => s.StripeSubscriptionId == "sub_new" && s.Status == "active");
    }

    [Fact]
    public async Task FreshApiReusesOpenSessionAndBlocksCompletionBeforeAndAfterWebhook()
    {
        await using var factory = await Factory();
        using var first = ApiWebApplicationFactory.CreateApiClient(factory);
        const string email = "restart@example.test";
        await Login(first, email);
        var url = await Checkout(first);

        await using var restarted = factory.WithWebHostBuilder(_ => { });
        using var client = ApiWebApplicationFactory.CreateApiClient(restarted);
        await Login(client, email, register: false);
        Assert.Equal(url, await Checkout(client));
        _stripe.Status = "complete";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        await DeliverSubscription(client, "created");
        _stripe.Failure = 503; // An active subscription should block even if Checkout lookup is unavailable.
        var calls = _stripe.Calls;
        await AssertAccess(client, true);
        Assert.Equal(calls, _stripe.Calls);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        Assert.Single(_stripe.Keys);
    }

    [Theory]
    [InlineData("active")]
    [InlineData("past_due")]
    [InlineData("trialing")]
    [InlineData("unpaid")]
    [InlineData("incomplete")]
    [InlineData("paused")]
    public async Task ExistingSubscriptionBlocksEvenWithNewerCanceledHistoryAndNoAttempt(string status)
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var user = await Login(client);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var existing = Subscription(user, "sub_current", status);
        db.BillingSubscriptions.AddRange(existing, Subscription(user, "sub_old", "canceled"));
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(Url, null)).StatusCode);
        Assert.Empty(_stripe.Keys);
        existing.Status = "incomplete_expired";
        await db.SaveChangesAsync();
        await Checkout(client);
        Assert.Single(_stripe.Keys);
    }

    private static BillingSubscription Subscription(string user, string id, string status) => new()
    {
        UserId = user, StripeSubscriptionId = id, StripeCustomerId = "cus_1", StripePriceId = "price_fake",
        Status = status, CreatedAtUtc = DateTimeOffset.UtcNow, UpdatedAtUtc = DateTimeOffset.UtcNow
    };

    [Fact]
    public async Task PaidInvoiceRestoresAccessAndLateFailureCannotRevokeIt()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var owner = await Login(client);
        await Checkout(client);
        await AssertAccess(client, false);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var subscriptions = db.BillingSubscriptions.AsNoTracking();

        var original = await DeliverInvoice("invoice.paid", "evt_initial");
        await AssertAccess(client, true);

        _stripe.SubscriptionStatus = "past_due";
        var failed = await DeliverInvoice("invoice.payment_failed", "evt_failure");
        Assert.Equal(original.Id, failed.Id);
        await AssertAccess(client, false);

        _stripe.SubscriptionStatus = "active";
        var recovered = await DeliverInvoice("invoice.paid", "evt_recovery");
        Assert.Equal(original.Id, recovered.Id);
        await AssertAccess(client, true);

        var late = await DeliverInvoice("invoice.payment_failed", "evt_late_failure");
        Assert.Equal(original.Id, late.Id);
        await AssertAccess(client, true);
        Assert.Equal(4, await db.ProcessedStripeEvents.CountAsync());

        async Task<BillingSubscription> DeliverInvoice(string type, string eventId)
        {
            var body = InvoiceBody(type, eventId);
            Assert.Equal(HttpStatusCode.OK, await StripeWebhook.Post(client, body));
            Assert.True(await db.ProcessedStripeEvents.AnyAsync(e => e.EventId == eventId));
            var row = await subscriptions.SingleAsync();
            Assert.Equal(owner, row.UserId);
            Assert.Equal(_stripe.SubscriptionId, row.StripeSubscriptionId);
            Assert.Equal(_stripe.SubscriptionStatus, row.Status);
            return row;
        }
    }

    [Fact]
    public async Task LatePaidInvoiceCannotRestoreCanceledAccess()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(client);
        await Checkout(client);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var subscriptions = db.BillingSubscriptions.AsNoTracking();

        var paid = InvoiceBody("invoice.paid", "evt_paid");
        Assert.Equal(HttpStatusCode.OK, await StripeWebhook.Post(client, paid));
        Assert.Equal("active", (await subscriptions.SingleAsync()).Status);
        await AssertAccess(client, true);

        _stripe.SubscriptionStatus = "canceled";
        await DeliverSubscription(client, "deleted");
        Assert.Equal("canceled", (await subscriptions.SingleAsync()).Status);
        await AssertAccess(client, false);

        var late = InvoiceBody("invoice.paid", "evt_late_paid");
        Assert.Equal(HttpStatusCode.OK, await StripeWebhook.Post(client, late));
        Assert.Equal(3, await db.ProcessedStripeEvents.CountAsync());
        Assert.Equal("canceled", (await subscriptions.SingleAsync()).Status);
        await AssertAccess(client, false);
    }

    [Fact]
    public async Task RejectedWebhooksKeepUserFreeAndAllowValidRetry()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        await Login(client);
        await Checkout(client);
        var checkoutCalls = _stripe.Calls;
        const string eventId = "evt_retry";
        var subscription = new { id = _stripe.SubscriptionId };
        var body = StripeWebhook.Body("customer.subscription.created", subscription, eventId);
        var live = StripeWebhook.Body("customer.subscription.created", subscription, eventId, live: true);

        Assert.Equal(HttpStatusCode.BadRequest, await StripeWebhook.Post(client, body, ""));
        Assert.Equal(HttpStatusCode.BadRequest, await StripeWebhook.Post(client, body, "invalid"));
        Assert.Equal(HttpStatusCode.BadRequest, await StripeWebhook.Post(client, body + " ", StripeWebhook.Sign(body)));
        Assert.Equal(HttpStatusCode.BadRequest, await StripeWebhook.Post(client, body, StripeWebhook.Sign(body, 600)));
        Assert.Equal(HttpStatusCode.BadRequest, await StripeWebhook.Post(client, live));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(checkoutCalls, _stripe.Calls);
        Assert.False(await db.BillingSubscriptions.AnyAsync());
        Assert.False(await db.ProcessedStripeEvents.AnyAsync());
        await AssertAccess(client, false);

        Assert.Equal(HttpStatusCode.OK, await StripeWebhook.Post(client, body));
        Assert.Equal(eventId, (await db.ProcessedStripeEvents.SingleAsync()).EventId);
        await AssertAccess(client, true);
    }

    private string InvoiceBody(string type, string eventId)
    {
        var invoice = new { parent = new { subscription_details = new { subscription = _stripe.SubscriptionId } } };
        return StripeWebhook.Body(type, invoice, eventId);
    }

    private async Task DeliverSubscription(HttpClient client, string action)
    {
        var body = StripeWebhook.Body($"customer.subscription.{action}", new { id = _stripe.SubscriptionId });
        Assert.Equal(HttpStatusCode.OK, await StripeWebhook.Post(client, body));
    }

    private sealed class StripeHandler : HttpMessageHandler
    {
        public int Calls;
        public List<string> Keys { get; } = [];
        public string Body = "";
        public string Status = "open";
        public string SubscriptionId = "sub_original";
        public string SubscriptionStatus = "active";
        public bool CancelAtPeriodEnd;
        public long? CancelAt;
        public int? Failure;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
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

            if (request.RequestUri!.AbsolutePath == $"/v1/subscriptions/{SubscriptionId}")
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        id = SubscriptionId, customer = "cus_1", status = SubscriptionStatus,
                        cancel_at_period_end = CancelAtPeriodEnd, cancel_at = CancelAt,
                        metadata = new { userId = QueryHelpers.ParseQuery(Body)["client_reference_id"].ToString() },
                        items = new { data = new[] { new { current_period_end = 1900000000,
                            price = new { id = "price_fake", product = "prod_fake" } } } }
                    })
                };
            var id = create ? $"cs_test_{Keys.Count}" : request.RequestUri!.Segments.Last();
            var status = create ? "open" : Status;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    id, @object = "checkout.session", status, mode = "subscription",
                    subscription = status == "complete" ? SubscriptionId : null,
                    client_reference_id = QueryHelpers.ParseQuery(Body)["client_reference_id"].ToString(),
                    url = status == "open" ? "https://checkout.stripe.com/c/pay/" + id : null
                })
            };
        }
    }
}
