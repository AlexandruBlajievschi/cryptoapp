using System.Net;
using System.Text.Json;
using backend.Test.TestDoubles;
using backend.Features.Markets.Exceptions;
using backend.Infrastructure.ExternalApis.AlternativeMe;
using backend.Test.TestDoubles.Http;

namespace backend.Test.Unit.Infrastructure.ExternalApis.AlternativeMe;

public class AlternativeMeClientTests
{
    private readonly RecordingLogger<AlternativeMeClient> _log = new();
    private static HttpClient CreateClient(HttpMessageHandler handler)
    {
        return new HttpClient(handler) { BaseAddress = new Uri("https://api.alternative.me/") };
    }

    [Theory]
    [InlineData("120")]
    [InlineData("Wed, 21 Oct 2037 07:28:00 GMT")]
    [InlineData(null)]
    public async Task GetLatest_RateLimitPreservesRetryAfter(string? retryAfter)
    {
        using var http = CreateClient(new FakeHttpMessageHandler(HttpStatusCode.TooManyRequests, "", retryAfter));
        var client = new AlternativeMeClient(http, _log);

        var exception = await Assert.ThrowsAsync<MarketDataProviderRateLimitException>(
            () => client.GetLatestAsync(CancellationToken.None));

        Assert.Equal(retryAfter, exception.RetryAfter);
        Assert.Equal(429, Assert.Single(_log.Attempts).Fields["StatusCode"]);
    }

    [Fact]
    public async Task GetLatest_HttpFailurePreservesStatus()
    {
        using var http = CreateClient(new FakeHttpMessageHandler(HttpStatusCode.ServiceUnavailable, ""));
        var client = new AlternativeMeClient(http, _log);

        var exception = await Assert.ThrowsAsync<MarketDataProviderException>(
            () => client.GetLatestAsync(CancellationToken.None));

        var cause = Assert.IsType<HttpRequestException>(exception.InnerException);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, cause.StatusCode);
    }

    [Fact]
    public async Task GetLatest_MalformedJsonPreservesCause()
    {
        using var http = CreateClient(new FakeHttpMessageHandler(HttpStatusCode.OK, "<html>"));
        var client = new AlternativeMeClient(http, _log);

        var exception = await Assert.ThrowsAsync<MarketDataProviderException>(
            () => client.GetLatestAsync(CancellationToken.None));

        Assert.IsType<JsonException>(exception.InnerException);
        Assert.Equal(200, Assert.Single(_log.Attempts).Fields["StatusCode"]);
        Assert.Equal("InvalidPayload", Assert.Single(_log.Events, e => e.Name == "ProviderFailure").Fields["Reason"]);
    }

    [Theory]
    [InlineData("""{"data":[]}""")]
    [InlineData("{}")]
    [InlineData("""{"data":null}""")]
    [InlineData("""{"data":[null]}""")]
    [InlineData("""{"data":[{},null]}""")]
    [InlineData("""{"data":[{"value":"32","timestamp":"1704067200","value_classification":"Fear"}],"metadata":{"error":"failed"}}""")]
    public async Task GetLatest_InvalidCollectionOrApiErrorThrowsProviderException(string body)
    {
        using var http = CreateClient(new FakeHttpMessageHandler(HttpStatusCode.OK, body));
        var client = new AlternativeMeClient(http, _log);

        await Assert.ThrowsAsync<MarketDataProviderException>(() => client.GetLatestAsync(CancellationToken.None));
    }

    [Fact]
    public async Task GetLatest_TimeoutThrowsProviderTimeout()
    {
        using var http = CreateClient(new SlowHttpMessageHandler());
        http.Timeout = TimeSpan.FromMilliseconds(100);
        var client = new AlternativeMeClient(http, _log);

        await Assert.ThrowsAsync<MarketDataProviderTimeoutException>(() => client.GetLatestAsync(CancellationToken.None));
        Assert.Equal("Timeout", Assert.Single(_log.Attempts).Fields["Outcome"]);
    }
}
