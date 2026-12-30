namespace backend.Infrastructure.ExternalApis.CoinMarketCap;

public sealed class CoinMarketCapOptions
{
    public string ApiKey { get; set; } = "";
    public TimeSpan TotalTimeout { get; set; }
    public TimeSpan AttemptTimeout { get; set; }
    public TimeSpan InitialBackoff { get; set; }
    public int MaxRetries { get; set; }
    public int CircuitFailureThreshold { get; set; }
    public TimeSpan CircuitBreakDuration { get; set; }

    public bool HasValidCircuitSettings() =>
        CircuitFailureThreshold > 0 && CircuitBreakDuration > TimeSpan.Zero;

    public bool HasValidRetrySettings() =>
        TotalTimeout > TimeSpan.Zero && TotalTimeout <= TimeSpan.FromSeconds(10)
        && AttemptTimeout > TimeSpan.Zero && AttemptTimeout <= TotalTimeout
        && InitialBackoff > TimeSpan.Zero && InitialBackoff < TotalTimeout
        && MaxRetries is >= 0 and <= 2;
}
