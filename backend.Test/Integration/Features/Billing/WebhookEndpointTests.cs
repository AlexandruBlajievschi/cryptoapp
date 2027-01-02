using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Infrastructure.ExternalApis.CoinMarketCap;
using backend.Infrastructure.Logging;
using backend.Test.TestDoubles.Http;
using Microsoft.Extensions.Configuration;
using backend.Features.Auth.Entities;
using BillingController = backend.Features.Billing.BillingController;
using BillingService = backend.Features.Billing.BillingService;
using backend.Infrastructure.ExternalApis.Stripe;
using Microsoft.Extensions.Logging;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Stripe;
using static backend.Test.TestDoubles.StripeWebhook;

namespace backend.Test.Integration.Features.Billing;

public class WebhookEndpointTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private readonly RecordingLogger<BillingController> _controllerLog = new();
    private readonly RecordingLogger<BillingService> _log = new();
    private readonly RecordingLogger<StripeSubscriptionClient> _operations = new();
    private IEnumerable<RecordingLogger<BillingService>.Entry> Webhooks =>
        _log.Events.Where(entry => entry.Name == "BillingWebhook");
    private IEnumerable<RecordingLogger<BillingService>.Entry> Syncs =>
        _log.Events.Where(entry => entry.Name == "SubscriptionSync");

    private readonly SubscriptionHandler _stripe = new();
    private static readonly object Subscription = new { id = "sub_1", status = "active" };
    private static readonly object Invoice = new { parent = new { subscription_details = new { subscription = "sub_1" } } };

    private async Task<ApiWebApplicationFactory> Factory(string? fileRoot = null)
    {
        var factory = await database.CreateFactoryAsync(services =>
        {
            if (fileRoot is null)
            {
                services.AddSingleton<ILogger<BillingController>>(_controllerLog);
                services.AddSingleton<ILogger<BillingService>>(_log);
                services.AddSingleton<ILogger<StripeSubscriptionClient>>(_operations);
            }
            else
            {
                var settings = new ConfigurationManager
                {
                    ["FileLogging:Enabled"] = "true",
                    ["FileLogging:RetentionDays"] = "14",
                    ["FileLogging:FileSizeLimitBytes"] = "10485760",
                    ["FileLogging:RetainedFileCountLimit"] = "50"
                };
                services.AddLogging(logging => logging.AddProviderFiles(settings, fileRoot));
                services.AddHttpClient<CoinMarketCapClient>().ConfigurePrimaryHttpMessageHandler(() =>
                    new FakeHttpMessageHandler(HttpStatusCode.TooManyRequests, """{"status":{"error_code":1010}}"""));
            }
            services.AddSingleton(_ => new SubscriptionService(new StripeClient("sk_test_fake",
                httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0))));
        });
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.AddRange(new AppUser { Id = "alice" }, new AppUser { Id = "bob" });
        await db.SaveChangesAsync();
        return factory;
    }

    [Fact]
    public async Task ProviderFilesRecordQuotaAndWebhookReplayWithoutSecrets()
    {
        var root = Directory.CreateTempSubdirectory("cryptoguide-");
        try
        {
            await using var factory = await Factory(root.FullName);
            using var client = ApiWebApplicationFactory.CreateApiClient(factory);
            for (var i = 0; i < 2; i++)
            {
                using var response = await client.GetAsync("/api/market/coins");
                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            }
            var body = Body("invoice.paid", Invoice, "evt_private");
            Assert.Equal(HttpStatusCode.OK, await Post(client, body));
            Assert.Equal(HttpStatusCode.OK, await Post(client, body));

            await CheckProviderFile(root.FullName);
        }
        finally
        {
            // The test server can finish releasing its log handle just after StopAsync returns.
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    root.Delete(recursive: true);
                    break;
                }
                catch (IOException error) when ((error.HResult & 0xffff) == 32 && attempt < 20)
                {
                    await Task.Delay(50);
                }
            }
        }
    }

    private static async Task CheckProviderFile(string root)
    {
        var path = Assert.Single(Directory.GetFiles(Path.Combine(root, "logs")));
        // The API is still running, so the reader must allow the sink to keep writing.
        using var reader = new StreamReader(System.IO.File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        var content = await reader.ReadToEndAsync();
        foreach (var marker in new[] { "alice", "sub_1", "cus_1", "evt_private", "sk_test_fake", "whsec_fake",
            "fake-cmc-key", "RequestPath", "RequestId", "Stripe-Signature", "https://" })
            Assert.DoesNotContain(marker, content);

        var entries = content.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        JsonElement SingleEvent(int id) => Assert.Single(entries, e => e.GetProperty("EventId").GetInt32() == id);
        Assert.Equal(429, SingleEvent(4001).GetProperty("StatusCode").GetInt32());
        Assert.Equal("MonthlyQuotaExceeded", SingleEvent(4002).GetProperty("Reason").GetString());
        Assert.Equal("Cooldown", SingleEvent(4003).GetProperty("Reason").GetString());
        Assert.Equal("Miss", SingleEvent(4004).GetProperty("CacheStatus").GetString());
        Assert.Equal("SubscriptionGet", SingleEvent(4005).GetProperty("Operation").GetString());
        var deliveries = entries.Where(e => e.GetProperty("EventId").GetInt32() == 4006).ToArray();
        Assert.Collection(deliveries,
            e => Assert.Equal("Processed", e.GetProperty("Outcome").GetString()),
            e => Assert.Equal("Duplicate", e.GetProperty("Outcome").GetString()));
        Assert.Equal("invoice.paid", deliveries[0].GetProperty("EventType").GetString());
        Assert.Equal("Created", SingleEvent(4007).GetProperty("Outcome").GetString());
        var trace = deliveries[0].GetProperty("TraceId").GetString();
        Assert.NotNull(trace);
        Assert.Equal(trace, SingleEvent(4005).GetProperty("TraceId").GetString());
        Assert.Equal(trace, SingleEvent(4007).GetProperty("TraceId").GetString());
    }

    [Fact]
    public async Task InvalidUtf8IsRejectedBeforeWebhookVerification()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        using var response = await client.PostAsync("/api/billing/webhook", new ByteArrayContent([0xff]));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var rejected = Assert.Single(_controllerLog.Events);
        Assert.Equal("Rejected", rejected.Fields["Outcome"]);
        Assert.Null(rejected.Fields["EventType"]);
        Assert.Empty(_log.Events);
        Assert.Empty(_operations.Events);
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
        Assert.Equal(4, Webhooks.Count(e => e.Fields["Outcome"] is "Rejected"));
        Assert.Equal("Ignored", Webhooks.Last().Fields["Outcome"]);
        Assert.All(Webhooks, e => Assert.Null(e.Fields["EventType"]));
        Assert.Empty(Syncs);
        _log.AssertExcludes("customer.created", "customer.subscription.created", "whsec_fake", "v1=", "sub_1", "cus_1");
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
        Assert.Equal(new[] { "Created", "Unchanged", "Updated", "Updated", "Updated", "Unchanged" },
            Syncs.Select(e => (string)e.Fields["Outcome"]!));
        Assert.Equal(true, Syncs.ElementAt(3).Fields["CancelAtPeriodEnd"]);
        Assert.Equal("active", Syncs.ElementAt(4).Fields["PreviousStatus"]);
        Assert.Equal("canceled", Syncs.Last().Fields["CurrentStatus"]);
        Assert.Equal("invoice.paid", Webhooks.Last().Fields["EventType"]);
        Assert.Equal(_stripe.Calls, _operations.Events.Count);
        Assert.All(_operations.Events, e => Assert.Equal("Success", e.Fields["Outcome"]));
        Assert.NotNull(Webhooks.Last().Fields["TraceId"]);
        Assert.Equal(Webhooks.Last().Fields["TraceId"], Syncs.Last().Fields["TraceId"]);
        Assert.Equal(Webhooks.Last().Fields["TraceId"], _operations.Events.Last().Fields["TraceId"]);
        _log.AssertExcludes("alice", "cus_1", "sub_1", "price_fake", "evt_", "userId");
        _operations.AssertExcludes("alice", "cus_1", "sub_1", "price_fake", "sk_test_fake");
    }

    [Fact]
    public async Task PostgreSqlRejectsDuplicateEventIdEvenWithoutWebhookHandler()
    {
        await using var factory = await Factory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ProcessedStripeEvents.Add(new()
        {
            EventId = "evt_duplicate", EventType = "invoice.paid", ProcessedAtUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        db.ProcessedStripeEvents.Add(new()
        {
            EventId = "evt_duplicate", EventType = "invoice.payment_failed", ProcessedAtUtc = DateTimeOffset.UtcNow
        });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("PK_ProcessedStripeEvents", postgres.ConstraintName);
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
        Assert.Single(Syncs);
        Assert.Single(Webhooks, e => e.Fields["Outcome"] is "Processed");
        Assert.Equal(3, Webhooks.Count(e => e.Fields["Outcome"] is "Duplicate"));
        _log.AssertExcludes(eventId, "sub_1", "alice", "cus_1");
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
        Assert.Equal(4, Webhooks.Count(e => e.Fields["Outcome"] is "ValidationFailed"));
        Assert.Single(Syncs);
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
        Assert.Equal("ProviderFailed", Assert.Single(Webhooks).Fields["Outcome"]);
        Assert.Empty(Syncs);
        _stripe.Fail = false;
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ProcessedStripeEvents\" ADD CONSTRAINT force_failure CHECK (false)");
        Assert.Equal(HttpStatusCode.InternalServerError, await Post(client, body));
        Assert.Equal("PersistenceFailed", Webhooks.Last().Fields["Outcome"]);
        Assert.Empty(Syncs);
        Assert.DoesNotContain(Webhooks, e => e.Fields["Outcome"] is "Processed");
        Assert.False(await db.BillingSubscriptions.AnyAsync());
        Assert.False(await db.ProcessedStripeEvents.AnyAsync());
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"ProcessedStripeEvents\" DROP CONSTRAINT force_failure");
        Assert.Equal(HttpStatusCode.OK, await Post(client, body));
        Assert.Equal("Processed", Webhooks.Last().Fields["Outcome"]);
        Assert.Equal("Created", Assert.Single(Syncs).Fields["Outcome"]);
        Assert.Equal(1, await db.ProcessedStripeEvents.CountAsync());
    }

    [Fact]
    public async Task UnknownStatusNeverReachesLogs()
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        _stripe.Status = "private-marker";
        Assert.Equal(HttpStatusCode.OK, await Post(client, Body("invoice.paid", Invoice)));
        Assert.Equal("Unknown", Assert.Single(Syncs).Fields["CurrentStatus"]);
        _log.AssertExcludes("private-marker");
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
