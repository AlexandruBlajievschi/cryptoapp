using System.Net;

namespace backend.Test.TestDoubles.Http;

internal sealed class FakeCoinMarketCapHandler : HttpMessageHandler
{
    public int Calls;
    public int? Id { get; set; } = 1;
    public string LastUpdated { get; set; } = "2026-01-01T00:00:00Z";
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public string? RetryAfter { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Interlocked.Increment(ref Calls);
        var id = Id.HasValue ? $"\"id\":{Id}," : "";
        var body = $$$"""
            {"data":[{ {{{id}}} "name":"Test","symbol":"T","cmc_rank":1,
              "quote":[{"symbol":"USD","price":2,"market_cap":50,"volume_24h":1,
              "percent_change_24h":0,"last_updated":"{{{LastUpdated}}}"}]}]}
            """;
        var response = new HttpResponseMessage(Status) { Content = new StringContent(body) };
        if (RetryAfter is not null) response.Headers.TryAddWithoutValidation("Retry-After", RetryAfter);
        return Task.FromResult(response);
    }
}
