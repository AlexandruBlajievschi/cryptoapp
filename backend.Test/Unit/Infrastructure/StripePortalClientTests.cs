using backend.Infrastructure.ExternalApis.Stripe;
using backend.Test.TestDoubles;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.BillingPortal;

namespace backend.Test.Unit.Infrastructure;

public class StripePortalClientTests
{
    private readonly RecordingLogger<StripePortalClient> _log = new();

    private StripePortalClient Client(Session? result) =>
        new(new Sessions(result), Options.Create(new StripeOptions()), _log);

    [Fact]
    public async Task LogsPortalSuccessWithoutUrlOrCustomer()
    {
        var client = Client(new Session
        {
            Id = "bps_test", Customer = "cus_a", Url = "https://billing.stripe.com/p/session/private"
        });
        await client.CreateAsync("cus_a", default);
        var entry = Assert.Single(_log.Events);
        Assert.Equal("PortalCreate", entry.Fields["Operation"]);
        Assert.Equal("Success", entry.Fields["Outcome"]);
        _log.AssertExcludes("bps_test", "cus_a", "https://");
    }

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
        Assert.Equal("InvalidResponse", Assert.Single(_log.Events).Fields["Outcome"]);
    }

    [Fact]
    public async Task DistinguishesTimeoutFromCallerCancellation()
    {
        var client = Client(null);
        var error = await Assert.ThrowsAsync<PortalProviderException>(() => client.CreateAsync("cus_a", default));
        Assert.True(error.Temporary);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.CreateAsync("cus_a", new CancellationToken(true)));
        Assert.Collection(_log.Events,
            e => Assert.Equal("Timeout", e.Fields["Outcome"]),
            e => Assert.Equal("Cancelled", e.Fields["Outcome"]));
    }

    private sealed class Sessions(Session? result) : SessionService
    {
        public override Task<Session> CreateAsync(SessionCreateOptions options, RequestOptions requestOptions,
            CancellationToken cancellationToken) => Task.FromResult(result ?? throw new TaskCanceledException());
    }
}
