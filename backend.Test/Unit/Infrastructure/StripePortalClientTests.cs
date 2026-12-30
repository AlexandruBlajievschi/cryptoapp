using backend.Infrastructure.ExternalApis.Stripe;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.BillingPortal;

namespace backend.Test.Unit.Infrastructure;

public class StripePortalClientTests
{
    private static StripePortalClient Client(Session? result) =>
        new(new Sessions(result), Options.Create(new StripeOptions()), NullLogger<StripePortalClient>.Instance);

    [Theory]
    [InlineData("cus_other", false, "https://billing.stripe.com/p/session/test")]
    [InlineData("cus_a", true, "https://billing.stripe.com/p/session/test")]
    [InlineData("cus_a", false, "https://billing.stripe.com.example.test/p/session/test")]
    [InlineData("cus_a", false, "http://billing.stripe.com/p/session/test")]
    [InlineData("cus_a", false, null)]
    public async Task RejectsInvalidSession(string customer, bool live, string? url)
    {
        var client = Client(new Session { Id = "bps_test", Customer = customer, Livemode = live, Url = url });
        var error = await Assert.ThrowsAsync<PortalProviderException>(() => client.CreateAsync("cus_a", default));
        Assert.False(error.Temporary);
    }

    [Fact]
    public async Task DistinguishesTimeoutFromCallerCancellation()
    {
        var client = Client(null);
        var error = await Assert.ThrowsAsync<PortalProviderException>(() => client.CreateAsync("cus_a", default));
        Assert.True(error.Temporary);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CreateAsync("cus_a", new CancellationToken(true)));
    }

    private sealed class Sessions(Session? result) : SessionService
    {
        public override Task<Session> CreateAsync(SessionCreateOptions options, RequestOptions requestOptions,
            CancellationToken cancellationToken) => Task.FromResult(result ?? throw new TaskCanceledException());
    }
}
