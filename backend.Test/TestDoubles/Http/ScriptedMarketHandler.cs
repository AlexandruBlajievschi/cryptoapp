namespace backend.Test.TestDoubles.Http;

internal sealed class ScriptedMarketHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
{
    public int Calls { get; private set; }
    public bool AllRequestsAuthenticated { get; private set; } = true;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        AllRequestsAuthenticated &= request.Headers.TryGetValues("X-CMC_PRO_API_KEY", out var keys)
            && keys.SequenceEqual(["fake-cmc-key"]);
        return Task.FromResult(respond(++Calls));
    }
}
