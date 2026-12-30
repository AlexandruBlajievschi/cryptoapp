using System.Net;
using System.Net.Http.Json;
using backend.Features.Auth.Entities;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Stripe;
using static backend.Test.TestDoubles.StripeWebhook;

namespace backend.Test.Integration.Features.Billing;

public class WebhookEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private readonly SubscriptionHandler _stripe = new();
    private static readonly object Subscription = new { id = "sub_1", status = "active" };
    private static readonly object Invoice = new { parent = new { subscription_details = new { subscription = "sub_1" } } };

    private async Task<ApiWebApplicationFactory> Factory()
    {
        var factory = await database.CreateFactoryAsync(services =>
            services.AddSingleton(_ => new SubscriptionService(new StripeClient("sk_test_fake",
                httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0)))));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.AddRange(new AppUser { Id = "alice" }, new AppUser { Id = "bob" });
        await db.SaveChangesAsync();
        return factory;
    }

    [Fact]
    public async Task UnsignedTamperedLiveAndUnrelatedEvents_DoNotTouchBilling()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var body = Body("customer.subscription.created", Subscription);
        Assert.Equal(HttpStatusCode.BadRequest, await Post(client, body, ""));
        Assert.Equal(HttpStatusCode.BadRequest, await Post(client, body, "invalid"));
        Assert.Equal(HttpStatusCode.BadRequest, await Post(client, body + " ", Sign(body)));
        Assert.Equal(HttpStatusCode.BadRequest, await Post(client, Body("customer.subscription.created", Subscription, live: true)));
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("customer.created", new { id = "cus_1" })));
        Assert.Equal(0, _stripe.Calls);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.BillingSubscriptions.AnyAsync());
        Assert.False(await db.ProcessedStripeEvents.AnyAsync());
    }

    [Fact]
    public async Task FullLifecycle_UsesCurrentStateEvenForALatePaidInvoice()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = db.BillingSubscriptions.AsNoTracking();

        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("checkout.session.completed",
            new { mode = "subscription", subscription = "sub_1" })));
        var first = await rows.SingleAsync();
        Assert.Equal("alice", first.UserId);
        Assert.Equal("cus_1", first.StripeCustomerId);
        Assert.Equal("sub_1", first.StripeSubscriptionId);
        Assert.Equal("price_fake", first.StripePriceId);
        Assert.Equal("active", first.Status);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1900000000), first.CurrentPeriodEndUtc);
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("customer.subscription.created", Subscription)));
        _stripe.Status = "past_due";
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("invoice.payment_failed", Invoice)));
        Assert.Equal("past_due", (await rows.SingleAsync()).Status);
        _stripe.Status = "active";
        _stripe.Cancel = true;
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("customer.subscription.updated", Subscription)));
        Assert.True((await rows.SingleAsync()).CancelAtPeriodEnd);
        _stripe.Status = "canceled";
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("customer.subscription.deleted", Subscription)));
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("invoice.paid", Invoice)));
        var last = await rows.SingleAsync();
        Assert.Equal(first.Id, last.Id);
        Assert.Equal("canceled", last.Status);
        Assert.Equal(6, await db.ProcessedStripeEvents.CountAsync());
    }

    [Fact]
    public async Task ConcurrentAndRepeatedDelivery_ProcessesOnce()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        const string eventId = "evt_paid";
        var body = Body("invoice.paid", Invoice, eventId);
        var results = await Task.WhenAll(Post(client, body), Post(client, body));
        Assert.All(results, status => Assert.Equal(HttpStatusCode.OK, status));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var subscriptions = db.BillingSubscriptions.AsNoTracking();
        var original = await subscriptions.SingleAsync();
        Assert.Equal("active", original.Status);

        Assert.Equal(HttpStatusCode.OK, await Post(client, body));
        _stripe.Status = "past_due";
        Assert.Equal(HttpStatusCode.OK, await Post(client, body));
        Assert.Equal(1, _stripe.Calls);
        Assert.Equal(eventId, (await db.ProcessedStripeEvents.SingleAsync()).EventId);
        var afterReplay = await subscriptions.SingleAsync();
        Assert.Equal(original.Id, afterReplay.Id);
        Assert.Equal(original.Status, afterReplay.Status);
        Assert.Equal(original.UpdatedAtUtc, afterReplay.UpdatedAtUtc);

        var next = Body("invoice.payment_failed", Invoice, "evt_failed");
        Assert.Equal(HttpStatusCode.OK, await Post(client, next));
        Assert.Equal(2, _stripe.Calls);
        Assert.Equal("past_due", (await subscriptions.SingleAsync()).Status);
        Assert.Equal(2, await db.ProcessedStripeEvents.CountAsync());
    }

    [Fact]
    public async Task UnknownUserWrongPlanAndOwnershipChanges_AreRejected()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        Task<HttpStatusCode> Send() => Post(client, Body("customer.subscription.updated", Subscription));
        _stripe.UserId = "missing";
        Assert.Equal(HttpStatusCode.BadRequest, await Send());
        _stripe.UserId = "alice";
        _stripe.Price = "price_wrong";
        Assert.Equal(HttpStatusCode.BadRequest, await Send());
        _stripe.Price = "price_fake";
        _stripe.Product = "prod_wrong";
        Assert.Equal(HttpStatusCode.BadRequest, await Send());
        _stripe.Product = "prod_fake";
        Assert.Equal(HttpStatusCode.OK, await Send());
        _stripe.UserId = "bob";
        Assert.Equal(HttpStatusCode.BadRequest, await Send());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal("alice", (await db.BillingSubscriptions.SingleAsync()).UserId);
        Assert.Equal(1, await db.ProcessedStripeEvents.CountAsync());
    }

    [Fact]
    public async Task FailedLookupAndFailedSave_LeaveEventRetryable()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var body = Body("invoice.paid", Invoice);
        _stripe.Fail = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await Post(client, body));
        _stripe.Fail = false;
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ProcessedStripeEvents\" ADD CONSTRAINT force_failure CHECK (false)");
        Assert.Equal(HttpStatusCode.InternalServerError, await Post(client, body));
        Assert.False(await db.BillingSubscriptions.AnyAsync());
        Assert.False(await db.ProcessedStripeEvents.AnyAsync());
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ProcessedStripeEvents\" DROP CONSTRAINT force_failure");
        Assert.Equal(HttpStatusCode.OK, await Post(client, body));
        Assert.Equal(1, await db.ProcessedStripeEvents.CountAsync());
    }

    private sealed class SubscriptionHandler : HttpMessageHandler
    {
        public int Calls;
        public string UserId = "alice";
        public string Status = "active";
        public string Price = "price_fake";
        public string Product = "prod_fake";
        public bool Cancel;
        public bool Fail;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/v1/subscriptions/sub_1", request.RequestUri!.AbsolutePath);
            if (Fail) throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    id = "sub_1", @object = "subscription", customer = "cus_1", status = Status,
                    livemode = false, metadata = new { userId = UserId }, cancel_at_period_end = Cancel,
                    items = new { data = new[] { new { current_period_end = 1900000000,
                        price = new { id = Price, product = Product } } } }
                })
            });
        }
    }
}
