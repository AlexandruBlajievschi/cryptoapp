using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using backend.Features.Billing;
using backend.Features.Billing.Entities;
using backend.Infrastructure.ExternalApis.Stripe;
using backend.Infrastructure.Persistence;
using backend.Test.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Stripe;
using BillingService = backend.Features.Billing.BillingService;
using static backend.Test.TestDoubles.StripeWebhook;

namespace backend.Test.Integration.Features.Billing;

public class SubscriptionReconciliationTests(PostgreSqlFixture database) : IClassFixture<PostgreSqlFixture>
{
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);
    private readonly RecordingLogger<SubscriptionReconciliationService> _log = new();
    private readonly Sandbox _stripe = new();

    private async Task<ApiWebApplicationFactory> Factory()
    {
        var sdk = new StripeClient("sk_test_fake",
            httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0));
        var factory = await database.CreateFactoryAsync(services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            services.AddSingleton<ILogger<SubscriptionReconciliationService>>(_log);
            services.AddSingleton(new SubscriptionService(sdk));
            services.AddKeyedSingleton<StripeSubscriptionClient>("recovery", (sp, _) =>
                sp.GetRequiredService<StripeSubscriptionClient>());
            services.PostConfigure<SubscriptionReconciliationOptions>(o => o.BatchSize = 1);
        });
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        _stripe.User = await CheckoutEndpointTests.Login(client);
        await PremiumTestAccount.SetAsync(factory.Services);
        return factory;
    }

    private static async Task Run(ApiWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SubscriptionReconciliationService>().RunAsync(default);
    }

    private async Task AdvanceUntil(Func<bool> done)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done())
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10, timeout.Token);
        }
    }

    [Fact]
    public async Task MissedRenewalScheduledEndPaymentFailureAndCancellationUseLocalEntitlements()
    {
        await using var factory = await Factory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<BillingService>();
        var user = _stripe.User;
        _clock.Advance(TimeSpan.FromDays(11));
        Assert.False(await service.HasPremiumAsync(user, default));
        _stripe.Scheduled = true;
        await Run(factory);
        var plan = await service.GetEntitlementsAsync(user, default);
        Assert.True(plan.IsPremium);
        Assert.True(plan.CancelAtPeriodEnd);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(Sandbox.End), plan.CurrentPeriodEndUtc);
        Assert.Equal(1, _stripe.Calls);

        _stripe.Status = "past_due";
        await Run(factory);
        Assert.False(await service.HasPremiumAsync(user, default));
        _stripe.Status = "active";
        await Run(factory);
        Assert.True(await service.HasPremiumAsync(user, default));
        _stripe.Status = "canceled";
        await Run(factory);
        await Run(factory);
        Assert.False(await service.HasPremiumAsync(user, default));
        Assert.Equal(4, _stripe.Calls);
        Assert.Equal("canceled", (await db.BillingSubscriptions.SingleAsync()).Status);
        Assert.Empty(await db.ProcessedStripeEvents.ToListAsync());
    }

    [Fact]
    public async Task InvalidResponsesAndFailedWritesPreserveVerifiedStateUntilExpiryAndCanRecover()
    {
        await using var factory = await Factory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<BillingService>();
        _stripe.Status = "canceled";
        foreach (var failure in new[] { "customer", "product", "price", "user", "id", "live", "invalid",
                     "unknown", "timeout", "500", "401", "404" })
        {
            _stripe.Failure = failure;
            await Run(factory);
            Assert.True(await service.HasPremiumAsync(_stripe.User, default));
            Assert.Equal(1, _log.Events.Last().Fields["Failed"]);
        }
        _stripe.Failure = "";
        await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "BillingSubscriptions" ADD CONSTRAINT force_failure CHECK ("Status" = 'active')""");
        await Run(factory);
        Assert.True(await service.HasPremiumAsync(_stripe.User, default));
        await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "BillingSubscriptions" DROP CONSTRAINT force_failure""");
        _clock.Advance(TimeSpan.FromDays(11));
        Assert.False(await service.HasPremiumAsync(_stripe.User, default));
        await Run(factory);
        Assert.Equal("canceled", (await db.BillingSubscriptions.SingleAsync()).Status);
        _log.AssertExcludes("sub_test", "cus_test", _stripe.User, "private-marker");
    }

    [Fact]
    public async Task RateLimitPausesLaterPagesAndOtherSubscriptionsRemainIndependent()
    {
        await using var factory = await Factory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var bob = await CheckoutEndpointTests.Login(client);
        BillingSubscription Other(string user, string id) => new()
        {
            UserId = user, StripeSubscriptionId = id, StripeCustomerId = "cus_" + id,
            StripePriceId = "price_fake", Status = "active", CurrentPeriodEndUtc = _clock.GetUtcNow().AddDays(1)
        };
        db.BillingSubscriptions.AddRange(Other(bob, "sub_bob"), Other(_stripe.User, "sub_second"));
        await db.SaveChangesAsync();

        _stripe.Failure = "429";
        var pass = Run(factory);
        await AdvanceUntil(() => _log.Events.Any(e => e.Fields.GetValueOrDefault("Outcome") is "RateLimited"));
        Assert.Equal(60L, _log.Events.Last().Fields["RemainingSeconds"]);
        using var free = ApiWebApplicationFactory.CreateApiClient(factory);
        await CheckoutEndpointTests.Login(free);
        Assert.Equal(HttpStatusCode.OK, (await free.GetAsync("/api/learning/lessons")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await free.GetAsync("/api/portfolio/transactions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await free.GetAsync("/api/billing/premium-check")).StatusCode);
        _clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(1, _stripe.Calls);
        _stripe.Failure = "";
        _stripe.Status = "canceled";
        await AdvanceUntil(() => pass.IsCompleted);
        await pass;
        Assert.Equal(3, _stripe.Calls);
        var retry = Run(factory);
        await AdvanceUntil(() => retry.IsCompleted);
        await retry;
        Assert.Equal("canceled", (await db.BillingSubscriptions.SingleAsync(s => s.StripeSubscriptionId == "sub_test")).Status);
        var service = scope.ServiceProvider.GetRequiredService<BillingService>();
        Assert.True(await service.HasPremiumAsync(_stripe.User, default));
        var response = await client.GetFromJsonAsync<JsonElement>("/api/billing/entitlements");
        Assert.True(response.GetProperty("data").GetProperty("isPremium").GetBoolean());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DelayedLookupAndSignedDeliverySerializeBeforeReadingStripe(bool recoveryFirst)
    {
        await using var factory = await Factory();
        using var client = ApiWebApplicationFactory.CreateApiClient(factory);
        var body = Body("customer.subscription.updated", new { id = "sub_test" });
        _stripe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task first = recoveryFirst ? Run(factory) : Post(client, body);
        await _stripe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        _stripe.Status = "canceled";
        Task second = recoveryFirst ? Post(client, body) : Run(factory);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Wait for real overlap. Starting two tasks alone can accidentally test serial execution.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!await db.Database.SqlQueryRaw<bool>("""
            SELECT EXISTS (
                SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
            ) AS "Value"
            """).SingleAsync(timeout.Token))
            await Task.Delay(10, timeout.Token);
        Assert.Equal(1, _stripe.Calls);
        _stripe.Gate.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal(HttpStatusCode.OK, await Post(client, body));
        Assert.Equal(2, _stripe.Calls);
        Assert.Equal("canceled", (await db.BillingSubscriptions.SingleAsync()).Status);
        Assert.Equal(1, await db.ProcessedStripeEvents.CountAsync());
    }

    [Fact]
    public async Task TwoWorkersShareOneScheduleAndStopDuringAnOutstandingLookup()
    {
        await using var factory = await Factory();
        var options = Options.Create(new SubscriptionReconciliationOptions
        {
            Enabled = true, Interval = TimeSpan.FromMinutes(5)
        });
        using var first = ActivatorUtilities.CreateInstance<SubscriptionReconciliationWorker>(factory.Services, options);
        using var second = ActivatorUtilities.CreateInstance<SubscriptionReconciliationWorker>(factory.Services, options);
        _stripe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await first.StartAsync(default);
        await _stripe.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await second.StartAsync(default);
        _clock.Advance(options.Value.Interval);
        Assert.Equal(1, _stripe.Calls);
        _stripe.Gate.SetResult();
        await AdvanceUntil(() => _log.Events.Any(e => e.Fields.ContainsKey("Checked")));
        _stripe.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _clock.Advance(options.Value.Interval);
        await AdvanceUntil(() => _stripe.Calls >= 2);
        await second.StopAsync(default);
        await first.StopAsync(default);
        Assert.Equal(2, _stripe.Calls);
        Assert.Equal(2, _log.Events.Count(e => e.Fields.GetValueOrDefault("Outcome") is "Started"));
    }

    [Fact]
    public async Task EmptyDatabaseAndTerminalHistoryNeverTriggerRetrieval()
    {
        await using var empty = await database.CreateFactoryAsync(services =>
            services.AddKeyedSingleton<StripeSubscriptionClient>("recovery", (sp, _) =>
                throw new InvalidOperationException("No lookup expected")));
        await Run(empty);
        await using var factory = await Factory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.BillingSubscriptions.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "incomplete_expired"));
        await Run(factory);
        Assert.Equal(0, _stripe.Calls);
        Assert.Equal(0, _log.Events.Last().Fields["Checked"]);
    }

    private sealed class Sandbox : HttpMessageHandler
    {
        public const long End = 2100000000;
        public string User = "";
        public string Failure = "";
        public string Status = "active";
        public bool Scheduled;
        public int Calls;
        public TaskCompletionSource? Gate;
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Assert.Equal(HttpMethod.Get, request.Method);
            var id = request.RequestUri!.Segments.Last();
            var status = Status;
            Entered.TrySetResult();
            if (Gate != null) await Gate.Task.WaitAsync(ct);
            if (Failure == "timeout") throw new TimeoutException();
            if (int.TryParse(Failure, out var code))
            {
                var response = new HttpResponseMessage((HttpStatusCode)code)
                {
                    Content = new StringContent("""{"error":{"message":"private-marker","type":"api_error"}}""")
                };
                response.Headers.TryAddWithoutValidation("Retry-After", "60");
                return response;
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    id = Failure == "id" ? "sub_wrong" : id, @object = "subscription",
                    customer = Failure == "customer" ? "cus_wrong" : "cus_test",
                    status = Failure == "invalid" ? "" : Failure == "unknown" ? "private-marker" : status, livemode = Failure == "live",
                    metadata = new { userId = Failure == "user" ? "other" : User },
                    cancel_at_period_end = Scheduled,
                    items = new { data = new[] { new { current_period_end = End,
                        price = new { id = Failure == "price" ? "wrong" : "price_fake",
                            product = Failure == "product" ? "wrong" : "prod_fake" } } } }
                })
            };
        }
    }
}
