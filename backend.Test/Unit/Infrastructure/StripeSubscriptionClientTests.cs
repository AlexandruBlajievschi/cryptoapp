using System.Net;
using backend.Infrastructure.ExternalApis.Stripe;
using backend.Test.TestDoubles;
using backend.Test.TestDoubles.Http;
using Stripe;

namespace backend.Test.Unit.Infrastructure;

public class StripeSubscriptionClientTests
{
    [Theory]
    [InlineData(429, "RateLimited")]
    [InlineData(503, "HttpFailure")]
    [InlineData(401, "HttpFailure")]
    [InlineData(200, "InvalidResponse")]
    public async Task LogsFailureWithoutProviderErrorOrIdentifiers(int status, string outcome)
    {
        var body = status == 200
            ? """{"id":"sub_private","object":"subscription","customer":"cus_private"}"""
            : """{"error":{"message":"secret@example.test","type":"api_error"}}""";
        using var http = new HttpClient(new FakeHttpMessageHandler((HttpStatusCode)status, body));
        var sdk = new StripeClient("sk_test_fake", httpClient: new SystemNetHttpClient(http, maxNetworkRetries: 0));
        var log = new RecordingLogger<StripeSubscriptionClient>();
        var client = new StripeSubscriptionClient(new SubscriptionService(sdk), log);

        await Assert.ThrowsAsync<SubscriptionUnavailableException>(() => client.GetAsync("sub_private", default));

        var entry = Assert.Single(log.Events);
        Assert.Equal("SubscriptionGet", entry.Fields["Operation"]);
        Assert.Equal(status, entry.Fields["StatusCode"]);
        Assert.Equal(outcome, entry.Fields["Outcome"]);
        log.AssertExcludes("sk_test_fake", "sub_private", "cus_private", "secret@example.test", "api_error");
    }
}
