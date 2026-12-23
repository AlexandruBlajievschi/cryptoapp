using backend.Infrastructure.ExternalApis.Stripe;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace backend.Test.Unit.Infrastructure;

public class StripeCheckoutClientTests
{
    private static StripeCheckoutClient Client(SessionService sessions) =>
        new(sessions, Options.Create(new StripeOptions { PriceId = "price_test" }),
            NullLogger<StripeCheckoutClient>.Instance);

    [Fact]
    public async Task TimeoutIsTemporary()
    {
        var failure = await Assert.ThrowsAsync<CheckoutProviderException>(() =>
            Client(new TimeoutService()).CreateAsync("alice", "attempt", CancellationToken.None));
        Assert.True(failure.Temporary);
    }

    [Fact]
    public async Task CallerCancellationPropagates()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(new TimeoutService()).CreateAsync("alice", "attempt", source.Token));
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
