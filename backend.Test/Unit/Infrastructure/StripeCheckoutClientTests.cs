using backend.Infrastructure.ExternalApis.Stripe;
using backend.Test.TestDoubles;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using backend.Test.TestDoubles.Http;
using System.Net;

namespace backend.Test.Unit.Infrastructure;

public class StripeCheckoutClientTests
{
    private readonly RecordingLogger<StripeCheckoutClient> _log = new();

    private StripeCheckoutClient Client(SessionService sessions) =>
        new(sessions, Options.Create(new StripeOptions { PriceId = "price_test" }),
            _log);

    [Fact]
    public async Task CreateAndRetrieveLogTimedOperationsWithoutSessionDetails()
    {
        const string body = """
            {"id":"cs_private","object":"checkout.session","mode":"subscription","status":"open",
             "client_reference_id":"alice","url":"https://checkout.stripe.com/c/pay/private"}
            """;
        using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, body));
        var sdk = new StripeClient("sk_test_fake", httpClient: new SystemNetHttpClient(http, maxNetworkRetries: 0));
        var client = Client(new SessionService(sdk));
        var created = await client.CreateAsync("alice", "attempt-private", default);
        await client.GetAsync(created.Id, "alice", default);

        Assert.Collection(_log.Events,
            e => Assert.Equal("CheckoutCreate", e.Fields["Operation"]),
            e => Assert.Equal("CheckoutGet", e.Fields["Operation"]));
        Assert.All(_log.Events, e =>
        {
            Assert.Equal("ProviderOperation", e.Name);
            Assert.Equal("Stripe", e.Fields["Provider"]);
            Assert.Equal(200, e.Fields["StatusCode"]);
            Assert.Equal("Success", e.Fields["Outcome"]);
            Assert.True(Assert.IsType<double>(e.Fields["DurationMs"]) >= 0);
        });
        _log.AssertExcludes("sk_test_fake", "alice", "cs_private", "https://", "attempt-private");
    }

    [Fact]
    public async Task IncompleteOrAmbiguousSessionHistoryCannotAuthorizeAnotherCheckout()
    {
        const string session = """{"id":"cs_private","mode":"subscription","client_reference_id":"alice"}""";
        string[] responses =
        [
            """{"object":"list","data":[]}""",
            """{"object":"list","has_more":false,"data":[{}]}""",
            $$"""{"object":"list","has_more":false,"data":[{{session}},{{session}}]}"""
        ];
        foreach (var body in responses)
        {
            using var http = new HttpClient(new FakeHttpMessageHandler(HttpStatusCode.OK, body));
            var sdk = new StripeClient("sk_test_fake", httpClient: new SystemNetHttpClient(http, maxNetworkRetries: 0));
            var client = Client(new SessionService(sdk));
            var now = DateTimeOffset.UtcNow;
            var failure = await Assert.ThrowsAsync<CheckoutProviderException>(() =>
                client.FindSessionIdAsync("alice", now.AddHours(-23), now, default));
            Assert.False(failure.Temporary);
        }
        _log.AssertExcludes("alice", "cs_private", "sk_test_fake");
    }

    [Fact]
    public async Task TimeoutIsTemporary()
    {
        var failure = await Assert.ThrowsAsync<CheckoutProviderException>(() =>
            Client(new TimeoutService()).CreateAsync("alice", "attempt", CancellationToken.None));
        Assert.True(failure.Temporary);
        Assert.Equal("Timeout", Assert.Single(_log.Events).Fields["Outcome"]);
    }

    [Fact]
    public async Task CallerCancellationPropagates()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(new TimeoutService()).CreateAsync("alice", "attempt", source.Token));
        Assert.Equal("Cancelled", Assert.Single(_log.Events).Fields["Outcome"]);
    }

    [Theory]
    [InlineData("bob", "https://checkout.stripe.com/c/pay/test")]
    [InlineData("alice", "https://checkout.stripe.com.example.test/")]
    [InlineData("alice", "http://checkout.stripe.com/")]
    [InlineData("alice", null)]
    public async Task RejectsWrongOwnerOrUnsafeUrl(string owner, string? url)
    {
        var failure = await Assert.ThrowsAsync<CheckoutProviderException>(() =>
            Client(new InvalidService(owner, url)).GetAsync("cs_test", "alice", CancellationToken.None));
        Assert.False(failure.Temporary);
        Assert.Equal("InvalidResponse", Assert.Single(_log.Events).Fields["Outcome"]);
        _log.AssertExcludes("cs_test", "alice", "bob", "http");
    }

    private sealed class TimeoutService : SessionService
    {
        public override Task<Session> CreateAsync(SessionCreateOptions options, RequestOptions requestOptions,
            CancellationToken cancellationToken) => throw new TaskCanceledException();
    }

    private sealed class InvalidService(string owner, string? url) : SessionService
    {
        public override Task<Session> GetAsync(string id, SessionGetOptions options, RequestOptions requestOptions,
            CancellationToken cancellationToken) => Task.FromResult(new Session
            {
                Id = id, ClientReferenceId = owner, Mode = "subscription", Status = "open", Url = url
            });
    }
}
