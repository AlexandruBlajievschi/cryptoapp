using backend.Features.Markets.Exceptions;
using Microsoft.Extensions.Options;

namespace backend.Infrastructure.ExternalApis.CoinMarketCap;

public sealed class CoinMarketCapCircuitBreaker(TimeProvider clock, IOptions<CoinMarketCapOptions> options)
{
    public enum Outcome
    {
        Success,
        Failure,
        Inconclusive // For example, the caller cancelled before we got a result.
    }

    private readonly Lock _gate = new();
    private readonly CoinMarketCapOptions _settings = options.Value;
    private int _failures;
    // Each time the circuit opens, older requests keep their original version.
    private long _circuitVersion;
    private DateTimeOffset? _openedAt;
    private bool _probeInProgress;

    private TimeSpan Remaining(DateTimeOffset openedAt) =>
        _settings.CircuitBreakDuration - (clock.GetUtcNow() - openedAt);

    public long Enter()
    {
        lock (_gate)
        {
            if (_openedAt is DateTimeOffset openedAt)
            {
                var remaining = Remaining(openedAt);
                if (remaining > TimeSpan.Zero || _probeInProgress)
                    throw new MarketCircuitOpenException(remaining);

                _probeInProgress = true;
            }

            return _circuitVersion;
        }
    }

    public void CheckRetry(long requestVersion)
    {
        lock (_gate)
        {
            // Another operation may have opened the circuit during backoff.
            if (requestVersion != _circuitVersion && _openedAt is DateTimeOffset openedAt)
                throw new MarketCircuitOpenException(Remaining(openedAt));
        }
    }

    public void Complete(long requestVersion, Outcome outcome)
    {
        lock (_gate)
        {
            // Operations admitted before the last break cannot change recovery state.
            if (requestVersion != _circuitVersion) return;

            var wasProbe = _probeInProgress;
            _probeInProgress = false;
            if (outcome == Outcome.Inconclusive) return;

            if (outcome == Outcome.Success)
            {
                _failures = 0;
                _openedAt = null;
                return;
            }

            _failures++;
            if (!wasProbe && _failures < _settings.CircuitFailureThreshold) return;

            _failures = 0;
            _openedAt = clock.GetUtcNow();
            _circuitVersion++;
        }
    }
}
