using Microsoft.Extensions.Internal;

namespace backend.Test.TestDoubles;

internal sealed class TestClock : TimeProvider, ISystemClock
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public DateTimeOffset UtcNow => _now;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(int seconds) => _now = _now.AddSeconds(seconds);
}
