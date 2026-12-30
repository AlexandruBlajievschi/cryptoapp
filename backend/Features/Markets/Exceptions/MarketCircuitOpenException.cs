namespace backend.Features.Markets.Exceptions;

public sealed class MarketCircuitOpenException(TimeSpan remaining)
    : MarketDataProviderException("Market data is temporarily unavailable.")
{
    public long RetryAfterSeconds { get; } = Math.Max(1, (long)Math.Ceiling(remaining.TotalSeconds));
}
